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
    // UI fixtures have no registered owner or native listeners.
    internal static void SetWarning(OwnedStructureFireStatus status, bool damaged, bool hot)
    {
        status.Apply(damaged, hot, false, static () => { });
        Require(status.Matches(damaged, hot), "Fixture warning did not change");
    }

    private static OwnedStructureFireStatus NewStatus(out StatusToggle danger)
    {
        var status = Empty<OwnedStructureFireStatus>();
        danger = StatusToggle.CreatePriorityStatus("Hot", "Hot");
        Set(status, "_danger", danger);
        Set(status, "_damage", StatusToggle.CreatePriorityStatus("Damage", "Damage"));
        return status;
    }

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
            var status = NewStatus(out var warning);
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

            var missing = new TimberbornOwnedStructureClosure(Guid.NewGuid(), false, true);
            var cold = new TimberbornOwnedStructureClosure(entity.EntityId, false, false);
            var shifted = api.Synchronize(new[] { missing, cold });
            Require(shifted.Unavailable == 1 && shifted.Open == 1 && first.IsUnblocked &&
                Apply(false).Open == 1 && ReferenceEquals(captured, status.ClosureComponents),
                "A shifted request lost its owner or borrowed another building's status");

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

            // A status replaced in its original slot still shares the same
            // native cache. The previous status must never receive this warning.
            var replacement = NewStatus(out _);
            Set(replacement, "_componentCache", cache);
            components[components.IndexOf(status)] = replacement;
            Require(Apply(true).Closed == 1 && replacement.Dangerous && !status.Dangerous,
                "Heat warning went to the old status");
            Require(Apply(false).Open == 1 && !replacement.Dangerous && next.IsUnblocked,
                "Replacement warning survived cooling");

            // Native blocking can synchronously replace the status between
            // preflight and publication. Never send a warning to either body.
            int slot = components.IndexOf(replacement);
            void ReplaceOnBlock(object sender, EventArgs args) => components[slot] = status;
            next.ObjectBlocked += ReplaceOnBlock;
            RequireRejected(() => Apply(true), "block");
            next.ObjectBlocked -= ReplaceOnBlock;
            Require(!replacement.Dangerous && !status.Dangerous, "Warned a replaced building");
            api.Release();
            Require(Apply(false).Open == 1 && next.IsUnblocked, "Discard retained a fire token");

            // StatusToggle invokes listeners after mutation. Even the last
            // building in the batch needs a fresh check before reporting success.
            void ReplaceOnWarning(object sender, EventArgs args) => components[slot] = replacement;
            warning.StatusToggled += ReplaceOnWarning;
            RequireRejected(() => Apply(true), "warning");
            warning.StatusToggled -= ReplaceOnWarning;
            Require(status.Dangerous && !replacement.Dangerous && !next.IsUnblocked,
                "A warning callback transferred heat or released the block");
            api.Release();
            Require(Apply(false).Open == 1 && next.IsUnblocked, "Discard kept the replaced status blocked");

            // A cooling building switches from heat to damage. If clearing
            // heat displaces the status, neither component may get a new icon.
            var cooled = NewStatus(out var heat);
            Set(cooled, "_componentCache", cache);
            components[slot] = cooled;
            Require(Apply(true).Closed == 1 && heat.IsActive, "Cooling fixture did not close");
            heat.StatusToggled += ReplaceOnWarning;
            var repair = new TimberbornOwnedStructureClosure(entity.EntityId, true, false);
            RequireRejected(() => api.Synchronize(new[] { repair }), "cooling");
            heat.StatusToggled -= ReplaceOnWarning;
            Require(!next.IsUnblocked && !heat.IsActive && !cooled.HasMarker(false) && replacement.Matches(false, false),
                "Published a repair warning after the heat listener replaced its owner");
            api.Release();

            // The displaced status still has its own warning. Reattach it
            // during reset to detect a release writing to the wrong owner.
            Require(Apply(true).Closed == 1 && replacement.Dangerous, "Reset fixture did not close");
            void ReplaceOnRelease(object sender, EventArgs args) => components[slot] = status;
            next.ObjectUnblocked += ReplaceOnRelease;
            RequireRejected(api.Release, "release");
            next.ObjectUnblocked -= ReplaceOnRelease;
            Require(next.IsUnblocked && status.Dangerous, "Reset erased a different warning");
            components[slot] = replacement;
            api.Release();
            Require(!replacement.Dangerous && status.Dangerous, "Reset did not clear the original warning");

            var current = replacement.ClosureComponents;
            Bind(host, building);
            Require(!current.Matches(entity, replacement), "Accepted a building linked to another cache");
            registry.RemoveEntity(entity);
            Require(Apply(true).Unavailable == 1 && next.IsUnblocked, "Closed a deleted entity");
            Debug.Log("BENCH closure preflight, shifted owner, replaced blocker and status, reopening, block, warning, cooling and release callbacks, changed cache and removal");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }

    private static void RequireRejected(Action apply, string callback)
    {
        try { apply(); }
        catch (InvalidOperationException error) when (error.Message == "Native structure changed during closure delivery.")
        { return; }
        throw new InvalidOperationException($"Accepted a change during a {callback} callback");
    }
}
