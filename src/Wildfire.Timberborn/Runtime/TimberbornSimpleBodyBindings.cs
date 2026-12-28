using Timberborn.BaseComponentSystem;
using Timberborn.Buildings;
using Timberborn.ConstructionSites;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Gathering;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.SimpleOutputBuildings;
using Timberborn.Stockpiles;
using Timberborn.Workshops;
using Timberborn.Yielding;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // Paths, ruins and buildings with a site and optional working stock.
    // The list can establish the absence of other roles but the remaining
    // yield of a scavenged ruin must be read again on every visit.
    private sealed record SimpleBodyBindings(NativeListSnapshot<object> Components, ConstructionSite? Site, Building? Building,
        BaseComponent? Store, Yielder[] Yielders, LivingNaturalResource? Life, BodyTemplate? Template)
    {
        internal static SimpleBodyBindings? Observe(EntityComponent entity, TimberbornInitialMaterialBody body,
            IReadOnlyList<TimberbornDeclaredInventory> inventories)
        {
            if (body.Shape is TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop or TimberbornInitialBodyShape.Vegetation ||
                inventories.Count > 2 || inventories.Count != 0 && !inventories[^1].Declaration.IsConstructionStock)
                return null;
            var site = entity.GetComponent<ConstructionSite>();
            if ((site is null) != (inventories.Count == 0)) return null;
            var components = new NativeListSnapshot<object>(entity.AllComponents);
            if (components.Items.Any(c => c is Cuttable or Gatherable)) return null;

            // Discovery already rejected duplicate roles and sorted the declarations.
            // Each supported store precedes the site. Never admit just one of the pair.
            BaseComponent? store = null;
            if (inventories.Count == 2)
            {
                if (body.Shape is not (TimberbornInitialBodyShape.Structure or TimberbornInitialBodyShape.Stockpile) ||
                    !SettledFieldWorker.SupportsStores)
                    return null;
                store = FindStore(components, inventories[0]);
                if (store is null) return null;
            }
            var yielders = OrderedYielders(components);
            if (yielders.Length != body.Yields.Count) return null;
            var building = entity.GetComponent<Building>();
            bool supported = site is null
                ? building is null && body.ConstructionResources is null && body.Inventories.Count == 0
                : building is not null && body.ConstructionResources is not null &&
                  body.Inventories.Count == inventories.Count && SettledFieldWorker.SupportsConstruction;
            var template = supported && !body.IsHarvestedTree
                ? BodyTemplate.Observe(entity, body.SpecId) : null;
            return new(components, site, building, store, yielders, entity.GetComponent<LivingNaturalResource>(),
                template is { Tree: false } ? template : null);
        }

        internal bool MatchesManaged(BodyCheck check)
        {
            var facts = check.Facts;
            var owner = check.OwnerCache;
            if (!MatchYielders(owner, facts.Body.Yields, Yielders, null, null)) return false;
            if (Site is null) return true;
            if (Building is null || !owner.Owns(Building) || facts.Body.ConstructionResources is not { } costs ||
                !TimberbornConstructionMaterials.Matches(Building.Spec, costs)) return false;

            // Preserve both role checks around the stock read for working buildings.
            var inventories = facts.Inventories;
            return Bound(owner, Site, inventories) && SameInventoryMaterialReadings(facts.Body.Inventories, inventories) &&
                (Store is null || Bound(owner, Site, inventories));
        }

        private bool Bound(NativeComponentOwner owner, ConstructionSite site, IReadOnlyList<TimberbornDeclaredInventory> inventories)
        {
            var paid = inventories[^1];
            if (!owner.Owns(site) || !owner.Owns(paid.Inventory) || !paid.Matches(site.Inventory)) return false;
            return Store is null || owner.Owns(Store) && owner.Owns(inventories[0].Inventory) && MatchesStore(Store, inventories[0]);
        }

        private static BaseComponent? FindStore(NativeListSnapshot<object> components, TimberbornDeclaredInventory binding)
        {
            foreach (var component in components.Items)
                if (component is BaseComponent role && MatchesStore(role, binding)) return role;
            return null;
        }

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

    internal static bool MatchesStore(BaseComponent role, TimberbornDeclaredInventory binding) =>
        (role, binding.Declaration.Role) switch
        {
            (Stockpile stock, TimberbornNativeInventoryRole.Stockpile) => binding.Matches(stock.Inventory),
            (Manufactory workshop, TimberbornNativeInventoryRole.Manufactory) => binding.Matches(workshop.Inventory),
            (SimpleOutputInventory output, TimberbornNativeInventoryRole.SimpleOutput) => binding.Matches(output.Inventory),
            _ => false
        };
}
