using Timberborn.Buildings;
using Timberborn.ConstructionSites;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Gathering;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Yielding;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // Paths, platforms and ruins have at most a construction inventory.
    // The list can establish the absence of other roles but the remaining
    // yield of a scavenged ruin must be read again on every visit.
    private sealed record SimpleBodyBindings(NativeListSnapshot<object> Components, ConstructionSite? Site, Building? Building,
        Yielder[] Yielders, LivingNaturalResource? Life, BodyTemplate? Template)
    {
        internal static SimpleBodyBindings? Observe(EntityComponent entity, TimberbornInitialMaterialBody body,
            IReadOnlyList<TimberbornDeclaredInventory> inventories)
        {
            if (body.Shape is TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop or TimberbornInitialBodyShape.Vegetation ||
                inventories.Count > 1 ||
                inventories.Count == 1 && inventories[0].Declaration.Role != TimberbornNativeInventoryRole.ConstructionSite)
                return null;
            var site = entity.GetComponent<ConstructionSite>();
            if ((site is null) != (inventories.Count == 0)) return null;
            var components = new NativeListSnapshot<object>(entity.AllComponents);
            if (components.Items.Any(c => c is Cuttable or Gatherable)) return null;
            var yielders = OrderedYielders(components);
            if (yielders.Length != body.Yields.Count) return null;
            // A template admits a worker check only for an ordinary object
            // with no building costs, or a building with just its site stock.
            var building = entity.GetComponent<Building>();
            bool supported = site is null
                ? building is null && body.ConstructionResources is null && body.Inventories.Count == 0
                : building is not null && body.ConstructionResources is not null &&
                  body.Inventories.Count == 1 && SettledFieldWorker.SupportsConstruction;
            var template = supported && !body.IsHarvestedTree
                ? BodyTemplate.Observe(entity, body.SpecId) : null;
            return new(components, site, building, yielders, entity.GetComponent<LivingNaturalResource>(),
                template is { Tree: false } ? template : null);
        }

        internal bool MatchesManaged(BodyCheck check)
        {
            var facts = check.Facts;
            var owner = check.OwnerCache;
            if (!MatchYielders(owner, facts.Body.Yields, Yielders, null, null)) return false;
            return Site is null || Building is not null &&
                MatchesSite(owner, Building, Site, facts.Body, facts.Inventories);
        }

        // Unity object validity stays on the game thread.
        internal bool HasLiveSite(CapturedNativeBody facts) =>
            Site is null || Site && facts.Inventories[0].Inventory;

        private TimberbornRetainedBodyObservation? _lastObservation;

        // This branch never covers growing plants, cuttings or harvest stock.
        internal TimberbornRetainedBodyObservation ReadState(BodyCheck check, TimberbornBodyInventoryDeclarations declarations)
        {
            var death = CurrentDeath(new(check.Entity), check.Facts.Body.Shape, Life);
            var state = new NativePlantState(check.Reason, death, false, null, false, false, false);
            return _lastObservation = state.Observe(declarations, _lastObservation);
        }

        internal bool Matches(EntityComponent entity, CapturedNativeBody captured)
        {
            var body = captured.Body;
            if (!Components.Matches(entity.AllComponents) || !MatchesConstruction(entity, body))
                return false;
            if (Yielders.Length != 0 && !MatchYielders(new(entity), body.Yields, Yielders, null, null)) return false;
            if (Site is null) return true;

            // A site can rebind or change its inventory without changing components.
            var binding = captured.Inventories[0];
            var inventory = binding.Inventory;
            return Site && inventory && ReferenceEquals(Site.GetComponent<EntityComponent>(), entity) &&
                ReferenceEquals(Site.Inventory, inventory) &&
                ReferenceEquals(inventory.GetComponent<EntityComponent>(), entity) &&
                binding.Declaration.ComponentName == inventory.ComponentName &&
                SameInventoryMaterialReadings(body.Inventories, captured.Inventories);
        }
    }

    // Component membership was checked against the admitted list. A delivery,
    // disabled store or rebound site can still change the reading in place.
    internal static bool MatchesSite(NativeComponentOwner owner, Building building, ConstructionSite site,
        TimberbornInitialMaterialBody body, IReadOnlyList<TimberbornDeclaredInventory> inventories)
    {
        if (inventories.Count != 1 || !inventories[0].Declaration.IsConstructionStock) return false;
        var binding = inventories[0];
        var inventory = binding.Inventory;
        return owner.Owns(building) && owner.Owns(site) && owner.Owns(inventory) &&
            ReferenceEquals(site.Inventory, inventory) && binding.Declaration.ComponentName == inventory.ComponentName &&
            body.ConstructionResources is { } costs && TimberbornConstructionMaterials.Matches(building.Spec, costs) &&
            SameInventoryMaterialReadings(body.Inventories, inventories);
    }
}
