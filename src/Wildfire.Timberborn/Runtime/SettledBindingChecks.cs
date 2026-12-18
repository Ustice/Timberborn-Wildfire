using Timberborn.EntitySystem;
using Timberborn.TemplateSystem;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // Name classification is stable for this spelling. It can be used only
    // after matching the entire component list and the live template name.
    private sealed record BodyTemplate(TemplateSpec Spec, string Name, bool Tree)
    {
        internal bool MatchesName => Spec.TemplateName == Name;

        internal bool Matches(PlantBindings plant) => MatchesName &&
            (!Tree || plant.Links.Cut is not { } cut || !TimberbornEntityComponentCells.HasActiveCuttableLeftover(cut));

        internal static BodyTemplate? Observe(EntityComponent entity, string name)
        {
            if (!entity.TryGetComponent<TemplateSpec>(out var spec) ||
                !TimberbornMaterialName.MatchesTemplate(name, spec.TemplateName) ||
                entity.GetComponent<NaturalWaterIntakeSpec>() is not null) return null;
            var facts = TimberbornMaterialName.Read(name);
            return facts.WaterSource ? null : new(spec, spec.TemplateName, facts.Tree);
        }
    }

    private int _checkedTogether;
    private long _plantDuration;

    private enum BindingMatch : byte { None, Plant, StandingTree, Simple }

    private sealed record BindingChecks(bool[] Managed, BindingMatch[] Live, NativeRegistryRevision Registry)
    {
        internal BindingMatch Accepted(int index) => Managed[index] ? Live[index] : BindingMatch.None;
    }

    private static PlantBindings? StandingPlant(BodyCheck check) =>
        check.Identity.Ordinary && !check.Facts.Body.IsHarvestedTree &&
        check.Facts.Plant is { Template: not null } plant ? plant : null;

    private BindingChecks? CheckBindings(NativeProjection projection, CheckedBodies walk, int? retainedPrefix = null)
    {
#if WILDFIRE_STREAM_PLANTS
        return null;
#else
        int size = projection.Bodies.Length;
        int count = retainedPrefix ?? size;
        if (count < size / 2 || !SettledFieldWorker.CanReadEntities(size)) return null;
        // Both readers stop before the first changed entity. The array is
        // indexed by the prior Guid order, including holes in that order.
        var registry = NativeRegistryRevision.Capture(_entities);
        bool registered = registry.Matches(projection.CheckedRegistry);
        var staging = retainedPrefix.HasValue ? null : walk.Readings;
        var result = new BindingChecks(new bool[size], new BindingMatch[size], registry);
        int ReadRange(int start, int end)
        {
            int inspected = 0;
            for (int i = start; i < end; i++)
            {
                int index = projection.ReadOrder[i];
                var check = projection.Bodies[index];
                if (check.Facts.Simple is { Template: not null } simple && check.Identity.Ordinary)
                {
                    result.Managed[index] = ManagedBindingMatches(check, simple.Components, registered) &&
                        simple.MatchesManaged(check);
                    continue;
                }
                if (StandingPlant(check) is not { } plant) continue;
                result.Managed[index] = ManagedBindingMatches(check, plant.Components, registered) &&
                    plant.MatchesAmounts(check.Facts) && plant.Links.Cut?.CanShowLeftoverModel != true &&
                    ManagedLinksMatch(check, plant);
                inspected++;
            }
            return inspected;
        }

        void ReadLive()
        {
            var roles = projection.World.InventoryDeclarations!.Rows;
            for (int i = 0; i < count; i++)
            {
                int index = projection.ReadOrder[i];
                var check = projection.Bodies[index];
                if (check.Facts.Simple is { Template: { } template } simple && check.Identity.Ordinary)
                {
                    if (LiveBlockMatches(check) && template.MatchesName && simple.HasLiveSite(check.Facts))
                        result.Live[index] = BindingMatch.Simple;
                    continue;
                }
                if (StandingPlant(check) is not { } plant) continue;
                bool tree = CanCheckTree(check, plant);
                if (!LivePlantMatches(check, plant, tree)) continue;
                if (tree)
                {
                    // A growth refresh can retain the old world's equivalent
                    // declarations. A membership rebuild publishes the checked
                    // body's own declarations, even if its sorted slot moves.
                    var declarations = retainedPrefix.HasValue ? check.Facts.Declarations : roles[index];
                    var state = plant.StageStandingTree(check.Facts.Body, declarations, walk.Pairing);
                    if (state is null) continue;
                    staging?.Record(index, state);
                }
                else if (!MatchesTreeHeight(check.Entity, check.Facts)) continue;
                result.Live[index] = tree ? BindingMatch.StandingTree : BindingMatch.Plant;
            }
        }

        // Launch both ranges from the game thread. Each writes disjoint
        // indices. Both joins must complete even if a live check throws.
        int split = count / 2;
        int second = 0;
        long other = 0;
        int first = SettledFieldWorker.ReadAlongside(() => ReadRange(0, split),
            () => second = SettledFieldWorker.ReadAlongside(() => ReadRange(split, count),
                ReadLive, out other), out _plantDuration);
        _plantDuration = Math.Max(_plantDuration, other);
        _checkedTogether = first + second;
        return result;
#endif
    }

    // Only immutable bindings choose the path. A changed native link or
    // harvest forces the complete serial check after both readers join.
    private static bool CanCheckTree(BodyCheck check, PlantBindings plant) =>
        check.Facts.Body.Shape == TimberbornInitialBodyShape.Tree && !plant.HasDeathRemoval && plant.Life is not null &&
        plant.Links is { Tree: not null, Cut: not null, ExpectedName: not null };

    // All standing plants have the same yield and harvest-stack checks.
    // Only the tree path also stages lifecycle state before the workers join.
    private static bool ManagedLinksMatch(BodyCheck check, PlantBindings plant)
    {
        var owner = check.OwnerCache;
        if (CanCheckTree(check, plant) &&
            (!owner.Owns(plant.Life!) || plant.Growth is { } growth && !owner.Owns(growth) ||
             !plant.Links.Supports(owner))) return false;
        if (!SameYieldOwners(owner, plant.Yielders)) return false;
        if (plant.Stack is not { } stack) return true;
        var binding = check.Facts.Inventories[0];
        return owner.Owns(stack) && ReferenceEquals(stack.Inventory, binding.Inventory) &&
            owner.Owns(binding.Inventory) && binding.Declaration.ComponentName == binding.Inventory.ComponentName;
    }

    // Workers read managed dictionaries, cache references, component lists,
    // named yields and stock. They cannot use Unity truthiness, component lookup
    // (may populate a cache), a model, or the native clock.
    private bool ManagedBindingMatches(BodyCheck check, NativeListSnapshot<object> components, bool registered)
    {
        var entity = check.Entity;
        return (registered || ReferenceEquals(_entities.GetEntity(check.Identity.Id), entity)) &&
            entity.EntityId == check.Facts.Body.EntityId && entity.EntityId == check.Identity.Id &&
            components.Matches(entity.AllComponents) && check.OwnerCache.Owns(entity) &&
            check.OwnerCache.Owns(check.Block) && check.Facts.Geometry.Placement.Equals(check.Block.Placement);
    }

    // Reading Blocks can fill a cache. Leave that and Unity validity on the game thread.
    private static bool LiveBlockMatches(BodyCheck check) =>
        check.Identity.Finished && ReferenceEquals(check.Facts.Geometry.Blocks, check.Block.Blocks);

    private static bool LivePlantMatches(BodyCheck check, PlantBindings plant, bool tree)
    {
        var facts = check.Facts;
        if (!tree && plant.Stack is { } stack && (!stack || !facts.Inventories[0].Inventory)) return false;
        return LiveBlockMatches(check) && plant.Template!.Matches(plant);
    }
}
