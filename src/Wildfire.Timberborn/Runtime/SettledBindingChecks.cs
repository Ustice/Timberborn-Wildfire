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

    internal enum BindingMatch : byte { None, Plant, StandingTree, Simple, StandingCrop }

    private static bool HasStagedLifecycle(BindingMatch match) =>
        match is BindingMatch.StandingTree or BindingMatch.StandingCrop;

    internal sealed record BindingChecks(bool[] Managed, BindingMatch[] Live, NativeRegistryRevision Registry,
        TimberbornInventoryDeclarationCapture? RetainedDeclarations)
    {
        internal BindingMatch Accepted(int index) => Managed[index] ? Live[index] : BindingMatch.None;

        // A facts-only refresh can keep the old world's equal declarations.
        // A membership rebuild always publishes the body's own instance.
        internal TimberbornBodyInventoryDeclarations DeclarationsAt(int index, TimberbornBodyInventoryDeclarations body) =>
            RetainedDeclarations is { } retained ? retained.Rows[index] : body;

        internal BindingMatch RebuiltLifecycle(int index, TimberbornBodyInventoryDeclarations body)
        {
            var match = Accepted(index);
            return HasStagedLifecycle(match) && ReferenceEquals(DeclarationsAt(index, body), body)
                ? match : BindingMatch.None;
        }
    }

    // Only the immutable capture chooses which checks to try. Neither a
    // candidate nor a single reader can authorize a retained observation.
    private static BindingMatch SelectBinding(TimberbornInitialMaterialBody body,
        PlantBindings? plant, SimpleBodyBindings? simple)
    {
        if (simple?.Template is not null) return BindingMatch.Simple;
        if (body.IsHarvestedTree || plant?.Template is null) return BindingMatch.None;
        if (plant.HasDeathRemoval || plant.Life is null || plant.Links.Cut is null || plant.Links.ExpectedName is null)
            return BindingMatch.Plant;
        return body.Shape switch
        {
            TimberbornInitialBodyShape.Tree when plant.Links.Tree is not null => BindingMatch.StandingTree,
            TimberbornInitialBodyShape.Crop when plant.Links.Crop is not null => BindingMatch.StandingCrop,
            _ => BindingMatch.Plant
        };
    }

    private sealed partial class CheckedBodies
    {
        partial void BeginBindingRead();
        partial void BeginLiveChecks();
        partial void EndLiveChecks();
        partial void BeginRange(int start);
        partial void EndRange(int start);
        partial void EndBindingRead(int inspected);

        private BindingChecks? CheckBindings(TimberbornInitialWorldProjectionProvider provider,
            NativeProjection projection, int count, TimberbornInventoryDeclarationCapture? retainedDeclarations)
        {
#if WILDFIRE_STREAM_PLANTS
            return null;
#else
            int size = projection.Bodies.Length;
            if (count < size / 2 || !SettledFieldWorker.CanReadEntities(size)) return null;

            // Both readers stop before the first changed entity. Results
            // keep the prior Guid slots, including holes in that ordering.
            var registry = NativeRegistryRevision.Capture(provider._entities);
            bool registered = registry.Matches(projection.CheckedRegistry);
            var result = projection.BeginBindings(registry, retainedDeclarations);
            int Read(int start, int end)
            {
                BeginRange(start);
                int plants = provider.ReadManagedBindings(projection, result.Managed, registered, start, end);
                EndRange(start);
                return plants;
            }

            BeginBindingRead();
            int inspected = SettledFieldWorker.ReadHalves(count, Read,
                () => ReadLiveBindings(projection, result, count));
            EndBindingRead(inspected);
            return result;
#endif
        }

        private void ReadLiveBindings(NativeProjection projection, BindingChecks checks, int count)
        {
            BeginLiveChecks();
            var live = checks.Live;
            for (int i = 0; i < count; i++)
            {
                int index = projection.ReadOrder[i];
                var check = projection.Bodies[index];
                var match = check.Candidate;
                if (match == BindingMatch.None) continue;
                if (check.Facts.Simple is { Template: { } template } simple)
                {
                    if (LiveBlockMatches(check) && template.MatchesName && simple.HasLiveSite(check.Facts))
                        live[index] = match;
                    continue;
                }
                if (check.Facts.Plant is not { } plant ||
                    !LivePlantMatches(check, plant, match == BindingMatch.StandingTree)) continue;
                if (HasStagedLifecycle(match))
                {
                    var declarations = checks.DeclarationsAt(index, check.Facts.Declarations);
                    if (match == BindingMatch.StandingCrop) plant.StageCrop(declarations, Pairing);
                    else if (!plant.TryStageStandingTree(check.Facts.Body, declarations, Pairing)) continue;
                }
                else if (!MatchesTreeHeight(check.Entity, check.Facts)) continue;
                live[index] = match;
            }
            EndLiveChecks();
        }
    }

    private int ReadManagedBindings(NativeProjection projection, bool[] managed, bool registered, int start, int end)
    {
        int inspected = 0;
        for (int i = start; i < end; i++)
        {
            int index = projection.ReadOrder[i];
            var check = projection.Bodies[index];
            if (check.Candidate == BindingMatch.None) continue;
            if (check.Facts.Simple is { Template: not null } simple)
            {
                managed[index] = ManagedBindingMatches(check, simple.Components, registered) &&
                    simple.MatchesManaged(check);
                continue;
            }
            if (check.Facts.Plant is not { } plant) continue;
            managed[index] = ManagedBindingMatches(check, plant.Components, registered) &&
                plant.MatchesAmounts(check.Facts) && plant.Links.Cut?.CanShowLeftoverModel != true &&
                ManagedLinksMatch(check, plant);
            inspected++;
        }
        return inspected;
    }

    // All standing plants have the same yield and harvest-stack checks.
    // Staged trees and crops also need ownership and active role links.
    private static bool ManagedLinksMatch(BodyCheck check, PlantBindings plant)
    {
        var owner = check.OwnerCache;
        if (HasStagedLifecycle(check.Facts.Candidate) &&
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
