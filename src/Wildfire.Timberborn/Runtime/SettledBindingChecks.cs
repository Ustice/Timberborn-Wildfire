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

    internal enum BindingMatch : byte { None, Plant, StandingTree, Simple, StandingCrop, HarvestedTree }

    // Capture history admitted this stump. A new or unowned remnant still
    // needs the stock and ownership decision in CaptureBodies.
    internal static BindingMatch AdmittedBinding(BindingMatch candidate, TimberbornInitialCaptureExclusion? reason,
        bool unownedRemnant)
    {
        if (unownedRemnant) return BindingMatch.None;
        if (candidate == BindingMatch.HarvestedTree)
            return reason == TimberbornInitialCaptureExclusion.TreeLeftover ? candidate : BindingMatch.None;
        return reason is null ? candidate : BindingMatch.None;
    }

    private static bool HasStagedLifecycle(BindingMatch match) =>
        match is BindingMatch.StandingTree or BindingMatch.StandingCrop;

    internal sealed record BindingChecks(bool[] Managed, BindingMatch[] Live, NativeRegistryRevision Registry,
        TimberbornInventoryDeclarationCapture? RetainedDeclarations)
    {
        internal BindingMatch Accepted(int index) => Managed[index] ? Live[index] : BindingMatch.None;

        // Rebuilding starts a new admission history. Record this dependency
        // again even when both readers confirmed the old stump and its stock.
        internal bool CanReadmitStump(int slot, Guid id, NativeAdmissionHistory history) =>
            Accepted(slot) == BindingMatch.HarvestedTree && history.WasOwned(id);

        // A facts-only refresh can keep the old world's equal declarations.
        // A membership rebuild always publishes the body's own instance.
        internal TimberbornBodyInventoryDeclarations DeclarationsAt(int index, TimberbornBodyInventoryDeclarations body) =>
            RetainedDeclarations is { } retained ? retained.Rows[index] : body;

        internal BindingMatch RebuiltLifecycle(int index, TimberbornBodyInventoryDeclarations body)
        {
            var match = Accepted(index);
            // Only standing plants have a staged observation tied to the old
            // declarations. For the others we reuse the links and read now.
            if (match is BindingMatch.Plant or BindingMatch.HarvestedTree) return match;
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
        if (plant?.Template is null) return BindingMatch.None;
        if (plant.HasDeathRemoval || plant.Life is null || plant.Links.Cut is null || plant.Links.ExpectedName is null)
            return body.IsHarvestedTree ? BindingMatch.None : BindingMatch.Plant;
        if (body.IsHarvestedTree)
            return plant.Template.Tree && plant.Stack is not null && plant.Links.Tree is not null
                ? BindingMatch.HarvestedTree : BindingMatch.None;
        return body.Shape switch
        {
            TimberbornInitialBodyShape.Tree when plant.Links.Tree is not null => BindingMatch.StandingTree,
            TimberbornInitialBodyShape.Crop when plant.Links.Crop is not null => BindingMatch.StandingCrop,
            _ => BindingMatch.Plant
        };
    }

    private sealed partial class CheckedBodies
    {
        partial void BeginBindingRead(int count);
        partial void BeginLiveChecks();
        partial void EndLiveChecks();
        partial void BeginRange(int start, int end);
        partial void EndRange(int start, int end);
        partial void EndBindingRead(int inspected);

        private BindingChecks? CheckBindings(ReadOnlyMemory<int> slots,
            TimberbornInventoryDeclarationCapture? retainedDeclarations)
        {
#if WILDFIRE_STREAM_PLANTS
            return null;
#else
            int size = _previous.Bodies.Length;
            if (slots.Length < size / 2 || !SettledFieldWorker.CanReadEntities(size)) return null;

            // Managed and live checks visit the same owners. Their results
            // stay indexed by the original Guid slots, including holes.
            var registry = NativeRegistryRevision.Capture(_provider._entities);
            bool registered = registry.Matches(_previous.CheckedRegistry);
            var result = _previous.BeginBindings(registry, retainedDeclarations);
            int Read(int start, int end)
            {
                BeginRange(start, end);
                int plants = _provider.ReadManagedBindings(_previous, result, registered,
                    slots.Span[start..end]);
                EndRange(start, end);
                return plants;
            }

            BeginBindingRead(slots.Length);
            int inspected = SettledFieldWorker.ReadBindings(slots.Length, Environment.ProcessorCount, Read,
                () => ReadLiveBindings(result, slots.Span));
            EndBindingRead(inspected);
            return result;
#endif
        }

        private void ReadLiveBindings(BindingChecks checks, ReadOnlySpan<int> slots)
        {
            BeginLiveChecks();
            var live = checks.Live;
            foreach (int index in slots)
            {
                var check = _previous.Bodies[index];
                var match = check.Candidate;
                if (match == BindingMatch.None || !LiveBlockMatches(check)) continue;
                if (check.Facts.Simple is { Template: { } template })
                {
                    if (template.MatchesName) live[index] = match;
                    continue;
                }
                if (check.Facts.Plant is not { } plant) continue;
                if (match == BindingMatch.HarvestedTree)
                {
                    if (plant.MatchesLiveRemnant(check.Facts)) live[index] = match;
                    continue;
                }
                if (!plant.Template!.Matches(plant)) continue;
                if (HasStagedLifecycle(match))
                {
                    var declarations = checks.DeclarationsAt(index, check.Facts.Declarations);
                    var state = plant.ReadStandingPlant(check.Facts.Body, declarations);
                    if (state is null) continue;
                    Plants.Set(index, check.Facts.Body, state);
                }
                else if (!MatchesTreeHeight(check.Entity, check.Facts)) continue;
                live[index] = match;
            }
            EndLiveChecks();
        }
    }

    private int ReadManagedBindings(NativeProjection projection, BindingChecks checks, bool registered, ReadOnlySpan<int> slots)
    {
        var managed = checks.Managed;
        int inspected = 0;
        foreach (int index in slots)
        {
            var check = projection.Bodies[index];
            if (check.Candidate == BindingMatch.None) continue;
            if (check.Facts.Simple is { Template: not null } simple)
            {
                managed[index] = ManagedBindingMatches(check, simple.Components, registered) &&
                    simple.MatchesManaged(check);
                continue;
            }
            if (check.Facts.Plant is not { } plant) continue;
            managed[index] = ManagedPlantMatches(check, plant, registered);
            inspected++;
        }
        return inspected;
    }

    private bool ManagedPlantMatches(BodyCheck check, PlantBindings plant, bool registered) =>
        ManagedBindingMatches(check, plant.Components, registered) && plant.MatchesManaged(check);

    // After planning, repeat both halves on the game thread. Always look up
    // the registry entry again and read the current stock and leftover model.
    private bool MatchesReadmittedStump(BodyCheck check) =>
        check.Facts.Plant is { } plant && ManagedPlantMatches(check, plant, registered: false) &&
        LiveBlockMatches(check) && plant.MatchesLiveRemnant(check.Facts);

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

    // BaseComponent tests its cache's GameObject for liveness. The worker
    // must match that same cache on the entity, block, stack or site and
    // inventory before this single Unity check can authorize the group.
    // Blocks can populate a cache, so read it here on the game thread.
    private static bool LiveBlockMatches(BodyCheck check) =>
        check.Identity.Finished && ReferenceEquals(check.Facts.Geometry.Blocks, check.Block.Blocks);
}
