using Timberborn.EntitySystem;
using Timberborn.Growing;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Gathering;
using Timberborn.GoodStackSystem;
using Timberborn.Yielding;
using Timberborn.TemplateSystem;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // An empty token proves that a plant was read in this walk. It cannot
    // retain the projection, native objects or other plants after the walk.
    private sealed class PlantReadToken { }

    // Name classification is stable for this spelling. It can be used only
    // after matching the entire component list and the live template name.
    private sealed record PlantTemplate(TemplateSpec Spec, string Name, bool Tree)
    {
        internal bool Matches(PlantBindings plant) => Spec.TemplateName == Name &&
            (!Tree || plant.Links.Cut is not { } cut || !TimberbornEntityComponentCells.HasActiveCuttableLeftover(cut));

        internal static PlantTemplate? Observe(EntityComponent entity, string name)
        {
            if (!entity.TryGetComponent<TemplateSpec>(out var spec) ||
                !TimberbornMaterialName.MatchesTemplate(name, spec.TemplateName) ||
                entity.GetComponent<NaturalWaterIntakeSpec>() is not null) return null;
            var facts = TimberbornMaterialName.Read(name);
            return facts.WaterSource ? null : new(spec, spec.TemplateName, facts.Tree);
        }
    }

    // A tree, crop or bush with only a harvest stack cannot acquire another component
    // type while every reference in the original component list is unchanged.
    // Keep mutable stock, role bindings, harvest status and yields live.
    private sealed record PlantBindings(NativeListSnapshot<object> Components, GoodStack? Stack, bool HasDeathRemoval,
        Yielder[] Yielders, TimberbornPlantEvidence.YieldLinks Links, Gatherable? Gather,
        Growable? Growth, LivingNaturalResource? Life, PlantTemplate? Template)
    {
        internal static PlantBindings? Observe(EntityComponent entity, TimberbornInitialMaterialBody body,
            IReadOnlyList<TimberbornDeclaredInventory> inventories)
        {
            if (body.Shape is not (TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop or TimberbornInitialBodyShape.Vegetation) ||
                body.ConstructionResources is not null || inventories.Count > 1 ||
                inventories.Count == 1 && inventories[0].Declaration.Role != TimberbornNativeInventoryRole.GoodStack)
                return null;
            if (body.Shape == TimberbornInitialBodyShape.Vegetation &&
                (body.Yields.Count != 1 || body.Yields[0].Role != TimberbornCapturedYieldRole.Gatherable)) return null;
            var stack = entity.GetComponent<GoodStack>();
            if ((stack is null) != (inventories.Count == 0)) return null;
            var components = new NativeListSnapshot<object>(entity.AllComponents);
            // Only the identities and canonical order are reusable. Every live
            // amount, spec, role link and component name must still match.
            var yielders = OrderedYielders(components);
            if (yielders.Length != body.Yields.Count) return null;
            return new(components, stack, TimberbornNativeYieldRemovalPolicy.ContainsRemoval(components.Items),
                yielders, TimberbornPlantEvidence.BindYield(entity, body), entity.GetComponent<Gatherable>(),
                entity.GetComponent<Growable>(), entity.GetComponent<LivingNaturalResource>(), PlantTemplate.Observe(entity, body.SpecId));
        }

        private TimberbornRetainedBodyObservation? _lastObservation;
        private PlantReadToken? _paired;

        internal TimberbornRetainedBodyObservation PairedState(PlantReadToken token) =>
            ReferenceEquals(_paired, token) && _lastObservation is { } current ? current :
                throw new InvalidOperationException("Plant reading is not from the current native walk.");

        // Called only after Matches succeeds in this synchronous dispatch.
        // The entire component list, including death-removal specs, matched.
        internal TimberbornRetainedBodyObservation ReadState(EntityComponent entity, TimberbornInitialMaterialBody body,
            TimberbornBodyInventoryDeclarations declarations, TimberbornInitialCaptureExclusion? exclusion,
            PlantReadToken? token = null)
        {
            var owner = NativeComponentOwner.Group(entity);
            var cut = Links.Cut;
            bool supported = !HasDeathRemoval && (body.Shape == TimberbornInitialBodyShape.Vegetation
                ? TimberbornPlantEvidence.HasBushYield(entity, body, Gather)
                : Links.Supports(owner));
            bool tree = supported && body.Shape == TimberbornInitialBodyShape.Tree;
            bool harvested = tree && Stack is not null && cut is not null && cut.CanShowLeftoverModel && cut.Yielder.IsYieldRemoved;
            bool empty = harvested && Stack!.Inventory.IsEmpty && !body.Inventories.Any(value => value.Stock.Count != 0);
            var state = new NativePlantState(exclusion, CurrentDeath(owner, body.Shape, Life), tree,
                CurrentGrowth(owner, Growth), supported && !tree, empty, harvested);
            return Publish(state, declarations, token);
        }

        // One clock reading governs both the fuel height and exact lifecycle
        // progress. Only the game thread touches the clock or observation cache.
        // The token cannot escape until every managed check has joined. On a
        // miss Record replaces this candidate or the walk loses its token.
        internal bool TryStageStandingTree(TimberbornInitialMaterialBody body,
            TimberbornBodyInventoryDeclarations declarations, PlantReadToken token)
        {
            float? growth = Growth?.GrowthProgress;
            if (!body.MatchesFuelHeight(growth)) return false;
            ObserveStandingTree(declarations, growth, token);
            return true;
        }

        internal TimberbornRetainedBodyObservation ReadStandingTree(TimberbornBodyInventoryDeclarations declarations) =>
            ObserveStandingTree(declarations, Growth?.GrowthProgress, null);

        private TimberbornRetainedBodyObservation ObserveStandingTree(
            TimberbornBodyInventoryDeclarations declarations, float? growth, PlantReadToken? token) =>
            Publish(new NativePlantState(null, Life!.IsDead, Tree: true, growth,
                FieldPlant: false, Empty: false, Harvested: false), declarations, token);

        private TimberbornRetainedBodyObservation Publish(NativePlantState state,
            TimberbornBodyInventoryDeclarations declarations, PlantReadToken? token)
        {
            _lastObservation = state.Observe(declarations, _lastObservation);
            _paired = token;
            return _lastObservation;
        }

        // Includes Unity object validity and lookups that can populate the component cache.
        internal bool MatchesLinks(EntityComponent entity, CapturedNativeBody captured)
        {
            if (!Components.Matches(entity.AllComponents)) return false;
            var owner = NativeComponentOwner.Group(entity);
            if (!SameYieldOwners(owner, Yielders)) return false;
            if (Stack is null) return true;
            var binding = captured.Inventories[0];
            var inventory = binding.Inventory;
            return Stack && inventory && owner.Owns(Stack) && ReferenceEquals(Stack.Inventory, inventory) &&
                owner.Owns(inventory) && binding.Declaration.ComponentName == inventory.ComponentName;
        }

        internal bool MatchesAmounts(CapturedNativeBody captured) =>
            SameYieldValues(captured.Body.Yields, Yielders, Links.Cut, Gather) &&
            SameInventoryMaterialReadings(captured.Body.Inventories, captured.Inventories);

        internal bool Matches(EntityComponent entity, CapturedNativeBody captured,
            TimberbornInitialWorldProjectionProvider provider)
        {
            if (!MatchesLinks(entity, captured) || !MatchesAmounts(captured)) return false;
            var body = captured.Body;
            var cut = Links.Cut;
            bool harvested = body.Shape == TimberbornInitialBodyShape.Tree && cut is not null && cut.CanShowLeftoverModel && cut.Yielder.IsYieldRemoved &&
                provider._plants.ObserveHarvest(entity, body) && ReadDeathState(entity, body.Shape) == true;
            return body.IsHarvestedTree == harvested;
        }
    }
}
