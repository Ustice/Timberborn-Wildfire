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

    // A tree, crop or bush with only a harvest stack cannot acquire another component
    // type while every reference in the original component list is unchanged.
    // Keep mutable stock, role bindings, harvest status and yields live.
    private sealed record PlantBindings(NativeListSnapshot<object> Components, GoodStack? Stack, bool HasDeathRemoval,
        Yielder[] Yielders, TimberbornPlantEvidence.YieldLinks Links, Gatherable? Gather,
        Growable? Growth, LivingNaturalResource? Life, BodyTemplate? Template)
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
                entity.GetComponent<Growable>(), entity.GetComponent<LivingNaturalResource>(), BodyTemplate.Observe(entity, body.SpecId));
        }

        private PlantObservationCache _observations;
        private PlantReadToken? _paired;

        internal TimberbornRetainedBodyObservation PairedState(PlantReadToken token) =>
            ReferenceEquals(_paired, token) && _observations.Current is { } current ? current :
                throw new InvalidOperationException("Plant reading is not from the current native walk.");

        // A joined plant has already matched its lifecycle owners and yield
        // role. Growth, death and stack emptiness are always live game reads.
        internal TimberbornRetainedBodyObservation ReadState(BodyCheck check,
            TimberbornBodyInventoryDeclarations declarations, BindingMatch match, PlantReadToken? token = null)
        {
            var state = match switch
            {
                BindingMatch.None => ReadSerialState(check),
                BindingMatch.Plant or BindingMatch.HarvestedTree =>
                    State(check, !HasDeathRemoval, Life!.IsDead, Growth?.GrowthProgress),
                _ => throw new InvalidOperationException("Unexpected plant binding for a lifecycle read.")
            };
            var observation = _observations.Observe(state, declarations);
            _paired = token;
            return observation;
        }

        private NativePlantState ReadSerialState(BodyCheck check)
        {
            var owner = NativeComponentOwner.Group(check.Entity);
            var body = check.Facts.Body;
            return State(check, !HasDeathRemoval && MatchesYieldRole(owner, body),
                CurrentDeath(owner, body.Shape, Life), CurrentGrowth(owner, Growth));
        }

        private NativePlantState State(BodyCheck check, bool supported, bool? dead, float? growth)
        {
            var body = check.Facts.Body;
            var tree = supported && body.Shape == TimberbornInitialBodyShape.Tree
                ? TimberbornPlantEvidence.TreeEvidence.FromSupported(body, HarvestStack) : default;
            return new(check.Reason, dead, tree.Supported, growth, supported && !tree.Supported, tree.Empty, tree.Harvested);
        }

        private bool MatchesYieldRole(NativeComponentOwner owner, TimberbornInitialMaterialBody body) =>
            body.Shape == TimberbornInitialBodyShape.Vegetation
                ? TimberbornPlantEvidence.HasBushYield(owner, body, Gather)
                : Links.Supports(owner);

        // One clock reading governs both the fuel height and exact lifecycle
        // progress. Only the game thread touches the clock or observation cache.
        // The token cannot escape until every managed check has joined. On a
        // miss Record replaces this candidate or the walk loses its token.
        internal bool TryStageStandingTree(TimberbornInitialMaterialBody body,
            TimberbornBodyInventoryDeclarations declarations, PlantReadToken token)
        {
            if (!_observations.TryObserveStandingTree(body, declarations, Growth?.GrowthProgress, Life!.IsDead))
                return false;
            _paired = token;
            return true;
        }

        internal void StageCrop(TimberbornBodyInventoryDeclarations declarations, PlantReadToken token)
        {
            _observations.ObserveStandingCrop(declarations, Growth?.GrowthProgress, Life!.IsDead);
            _paired = token;
        }

        // Only for an already admitted harvested tree. The game thread checks
        // its model and lifecycle again, even if the stored logs have not moved.
        internal bool MatchesLiveRemnant(CapturedNativeBody facts) =>
            Template is { MatchesName: true } && Life is { IsDead: true } && HasLiveStack(facts) &&
            Links.Cut is { } cut && TimberbornPlantEvidence.HasRemovedWood(cut) &&
            TimberbornEntityComponentCells.HasActiveCuttableLeftover(cut);

        // The worker can compare existing cache references. It cannot resolve
        // components, test Unity liveness or read the growth clock.
        internal bool MatchesManaged(BodyCheck check)
        {
            var facts = check.Facts;
            var owner = check.OwnerCache;
            if (!MatchesMaterials(owner, facts) || Life is null || !owner.Owns(Life) ||
                Growth is not null && !owner.Owns(Growth)) return false;
            if (facts.Candidate != BindingMatch.HarvestedTree && Links.Cut?.CanShowLeftoverModel == true)
                return false;
            // Death removal rules out retention without a role lookup. Every
            // other miss needs serial resolution, including split caches.
            return HasDeathRemoval || MatchesYieldRole(owner, facts.Body);
        }

        // Serial reads can resolve the owner through a different cache.
        private bool HasLiveStack(CapturedNativeBody facts) =>
            Stack is null || Stack && facts.Inventories[0].Inventory;

        private bool MatchesStackOwner(NativeComponentOwner owner, CapturedNativeBody facts)
        {
            if (Stack is null) return true;
            var binding = facts.Inventories[0];
            var inventory = binding.Inventory;
            return owner.Owns(Stack) && ReferenceEquals(Stack.Inventory, inventory) &&
                owner.Owns(inventory) && binding.Declaration.ComponentName == inventory.ComponentName;
        }

        private bool MatchesMaterials(NativeComponentOwner owner, CapturedNativeBody captured) =>
            MatchYielders(owner, captured.Body.Yields, Yielders, Links.Cut, Gather) &&
            MatchesStackOwner(owner, captured) &&
            SameInventoryMaterialReadings(captured.Body.Inventories, captured.Inventories);

        // Only after the full component list, yield roles and owned inventory match.
        // The cut, decorator links and lifecycle can still change in place.
        private GoodStack? HarvestStack => TimberbornPlantEvidence.HasRemovedWood(Links.Cut) ? Stack : null;

        private bool IsHarvestedTree(NativeComponentOwner owner, TimberbornInitialMaterialBody body) =>
            body.Shape == TimberbornInitialBodyShape.Tree && HarvestStack is not null &&
            !HasDeathRemoval && Links.Supports(owner) && CurrentDeath(owner, body.Shape, Life) == true;

        internal bool Matches(EntityComponent entity, CapturedNativeBody captured)
        {
            if (!Components.Matches(entity.AllComponents)) return false;
            var owner = NativeComponentOwner.Group(entity);
            return HasLiveStack(captured) && MatchesMaterials(owner, captured) &&
                captured.Body.IsHarvestedTree == IsHarvestedTree(owner, captured.Body);
        }
    }
}
