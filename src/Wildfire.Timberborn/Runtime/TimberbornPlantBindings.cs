using Timberborn.Common;
using Timberborn.EntitySystem;
using Timberborn.Growing;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Gathering;
using Timberborn.GoodStackSystem;
using Timberborn.Yielding;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // An empty token proves that a plant was read in this walk. It cannot
    // retain the projection, native objects or other plants after the walk.
    private sealed class PlantReadToken { }

    // A tree or crop with only a harvest stack cannot acquire another component
    // type while every reference in the original component list is unchanged.
    // Keep mutable stock, role bindings, harvest status and yields live.
    private sealed record PlantBindings(object[] Components, GoodStack? Stack, bool HasDeathRemoval,
        Yielder[] Yielders, TimberbornPlantEvidence.YieldLinks Links, Gatherable? Gather,
        Growable? Growth, LivingNaturalResource? Life)
    {
        internal static PlantBindings? Observe(EntityComponent entity, TimberbornInitialMaterialBody body,
            IReadOnlyList<TimberbornDeclaredInventory> inventories)
        {
            if (body.Shape is not (TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop) ||
                body.ConstructionResources is not null || inventories.Count > 1 ||
                inventories.Count == 1 && inventories[0].Declaration.Role != TimberbornNativeInventoryRole.GoodStack)
                return null;
            var stack = entity.GetComponent<GoodStack>();
            if ((stack is null) != (inventories.Count == 0)) return null;
            var components = entity.AllComponents.ToArray();
            // Only the identities and canonical order are reusable. Every live
            // amount, spec, role link and component name must still match.
            var yielders = components.OfType<Yielder>().OrderBy(yielder => yielder.ComponentName, StringComparer.Ordinal).ToArray();
            if (yielders.Length != body.Yields.Count) return null;
            return new(components, stack, TimberbornNativeYieldRemovalPolicy.ContainsRemoval(components),
                yielders, TimberbornPlantEvidence.BindYield(entity, body), entity.GetComponent<Gatherable>(),
                entity.GetComponent<Growable>(), entity.GetComponent<LivingNaturalResource>());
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
            var cut = Links.Cut;
            bool supported = !HasDeathRemoval && Links.Supports(entity);
            bool tree = supported && body.Shape == TimberbornInitialBodyShape.Tree;
            bool harvested = tree && Stack is not null && cut is not null && cut.CanShowLeftoverModel && cut.Yielder.IsYieldRemoved;
            bool empty = harvested && Stack!.Inventory.IsEmpty && !body.Inventories.Any(value => value.Stock.Count != 0);
            var state = new NativePlantState(exclusion, CurrentDeath(entity, body.Shape, Life), tree,
                CurrentGrowth(entity, Growth), supported && !tree, empty, harvested);
            _lastObservation = state.Observe(declarations, _lastObservation);
            _paired = token;
            return _lastObservation;
        }

        internal bool Matches(EntityComponent entity, CapturedNativeBody captured,
            TimberbornInitialWorldProjectionProvider provider)
        {
            var body = captured.Body;
            if (!ComponentIdentity.Same(Components, entity.AllComponents)) return false;
            if (Stack is not null)
            {
                var binding = captured.Inventories[0];
                var inventory = binding.Inventory;
                if (!Stack || !inventory || !ReferenceEquals(Stack.GetComponent<EntityComponent>(), entity) ||
                    !ReferenceEquals(Stack.Inventory, inventory) ||
                    !ReferenceEquals(inventory.GetComponent<EntityComponent>(), entity) ||
                    binding.Declaration.ComponentName != inventory.ComponentName) return false;
            }
            var cut = Links.Cut;
            if (!MatchYielders(entity, body.Yields, Yielders, cut, Gather) ||
                !SameInventoryMaterialReadings(body.Inventories, captured.Inventories)) return false;
            bool harvested = body.Shape == TimberbornInitialBodyShape.Tree && cut is not null && cut.CanShowLeftoverModel && cut.Yielder.IsYieldRemoved &&
                provider._plants.ObserveHarvest(entity, body) && ReadDeathState(entity, body.Shape) == true;
            return body.IsHarvestedTree == harvested;
        }
    }
}

internal static class ComponentIdentity
{
    // This struct wraps a live list. Compare each reference on every read,
    // using its concrete indexer in the inner loop on Mono.
    internal static bool Same(object[] captured, ReadOnlyList<object> current)
    {
        if (captured.Length != current.Count) return false;
        for (int i = 0; i < captured.Length; i++)
            if (!ReferenceEquals(captured[i], current[i])) return false;
        return true;
    }
}
