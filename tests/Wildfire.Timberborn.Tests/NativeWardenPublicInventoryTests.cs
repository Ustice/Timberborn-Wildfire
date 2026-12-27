using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeWardenPublicInventoryTests
{
    private const string Station = "FireResponse.WardenStation";
    private const string Tower = "Mist.MistTower";
    private const string Equipment = "FireResponse.WardenEquipment";

    [Fact]
    public void ShowerOffersHaulersAJobForStoredSoapWithoutAnOperatingHerbalist()
    {
        using var f = new Fixture();
        var (dish, weight, incoming) = f.Shower();
        Assert.Equal("Wildfire.SoapDish", f.Get(dish, "ComponentName"));
        f.Call(f.District, "Add", dish);
        Assert.Same(dish, Assert.Single(f.Capacity("WildfireSoap")));
        Assert.Empty(f.Capacity("Water"));
        Assert.True(f.IsTaking(dish, "WildfireSoap"));
        Assert.Equal(1f, weight());

        var blocker = new object();
        f.Call(f.Blockable!, "Block", blocker);
        Assert.Null(weight());
        f.Call(f.Blockable!, "Unblock", blocker);
        f.Call(dish, "GiveExisting", f.Amount(2, "WildfireSoap"));
        Assert.Equal(.5f, weight());
        Assert.Equal(0, incoming());
        var delivery = f.Amount(2, "WildfireSoap");
        f.Call(dish, "ReserveCapacity", delivery);
        Assert.Equal(2, incoming());
        Assert.False(f.IsTaking(dish, "WildfireSoap"));
        Assert.Empty(f.Capacity("WildfireSoap"));

        f.Call(dish, "UnreserveCapacity", delivery);
        Assert.Equal(0, incoming());
        Assert.Equal(.5f, weight());
        f.Call(dish, "GiveExisting", delivery);
        Assert.Equal(0, incoming());
        Assert.False(f.IsTaking(dish, "WildfireSoap"));
    }

    [Fact]
    public void PublicStationInputUsesNativeEmptyingAndBlockingAdmission()
    {
        using var f = new Fixture();
        var components = f.StationTemplateTypes();
        foreach (string name in new[] { "Emptiable", "EmptyInventoriesWorkplaceBehavior", "RemoveUnwantedStockWorkplaceBehavior", "EmptiableHaulBehaviorProvider", "UnwantedStockHaulBehaviorProvider" })
            Assert.Single(components, t => t == f.T("Timberborn.Emptying", name));
        Assert.Contains(f.T("Timberborn.BlockingSystem", "BlockableObject"), components);
        var inventory = f.Inventory(Station);
        f.VerifyHaulProviders();
        Assert.Equal("Wildfire.WardenStation", f.Get(inventory, "ComponentName"));
        Assert.True((bool)f.Get(inventory, "PublicInput")!);
        Assert.False((bool)f.Get(inventory, "PublicOutput")!);
        f.Call(f.District, "Add", inventory);
        Assert.Contains(inventory, f.Capacity());
        Assert.True(f.IsTaking(inventory));

        f.Call(f.Emptiable!, "MarkForEmptyingWithoutStatus");
        Assert.False(f.IsTaking(inventory));
        f.Set(f.Emptiable!, "<IsMarkedForEmptying>k__BackingField", false);
        var blocker = new object();
        f.Call(f.Blockable!, "Block", blocker);
        Assert.False(f.IsTaking(inventory));
        f.Call(f.Blockable!, "Unblock", blocker);
        Assert.True(f.IsTaking(inventory));
        Assert.Contains(inventory, f.Capacity("WildfireFoam"));
        f.Call(inventory, "ReserveCapacity", f.Amount(20));
        Assert.False(f.IsTaking(inventory));
        Assert.Empty(f.Capacity());
        Assert.Contains(inventory, f.Capacity("WildfireFoam"));
        f.Call(inventory, "ReserveCapacity", f.Amount(4, "WildfireFoam"));
        Assert.Empty(f.Capacity("WildfireFoam"));
        Assert.Equal(0, f.Call(inventory, "AmountInStock", "Water"));
    }

    [Theory]
    [InlineData(Station)]
    [InlineData(Tower)]
    public void OperatorDoesNotRefillAnEmptyingPostOrReplaceAReservation(string post)
    {
        using var f = new Fixture();
        var inventory = f.Inventory(post);
        var (canFetch, reserver) = f.Operator(inventory);
        Assert.True(canFetch());
        f.Call(f.Emptiable!, "MarkForEmptyingWithoutStatus");
        Assert.False(canFetch());
        f.Set(f.Emptiable!, "<IsMarkedForEmptying>k__BackingField", false);
        Assert.True(canFetch());

        f.Call(reserver, "ReserveCapacity", inventory, f.Amount(1));
        Assert.False(canFetch());
        Assert.Equal(1, f.Call(inventory, "ReservedCapacity", "Water"));
    }

    [Fact]
    public void MissingValidatorReproducesActualPickerFailureWhilePrivateEquipmentIsNeverCandidate()
    {
        using var f = new Fixture();
        var station = f.Inventory(Station, includeValidator: false);
        f.Call(f.District, "Add", station);
        Assert.Contains(station, f.Capacity());
        var failure = Assert.Throws<TargetInvocationException>(() => f.IsTaking(station));
        Assert.IsType<NullReferenceException>(failure.InnerException);
        var equipment = f.Inventory(Equipment, includeValidator: false);
        Assert.False((bool)f.Get(equipment, "PublicInput")!);
        Assert.False((bool)f.Get(equipment, "PublicOutput")!);
        f.Call(f.District, "Add", equipment);
        Assert.DoesNotContain(equipment, f.Capacity());
        Assert.Same(station, Assert.Single(f.Capacity()));
    }

    [Fact]
    public void StationCanOrderFoamWhenTheLastPublicWaterIsReserved()
    {
        using var f = new Fixture();
        var (station, tank) = f.CreateInventory(Station);
        f.Call(f.District, "Add", tank);
        f.Call(station, "SetReserveTarget", 16);
        Assert.Equal(("Water", 16, false), f.Order(station));
        f.Call(tank, "GiveExisting", f.Amount(5));
        var (source, _) = f.BellWithWater(1);
        Assert.Equal(("Water", 11, FoamFallback: true), f.Order(station));
        Assert.Equal(("Water", 11, FoamFallback: false), f.Order(station, allowFoam: false));
        f.Call(source, "ReserveStock", f.Amount(1));
        Assert.Equal(("WildfireFoam", 4, false), f.Order(station));
        Assert.Equal(("Water", 11, FoamFallback: false), f.Order(station, allowFoam: false));
        f.Call(tank, "ReserveCapacity", f.Amount(3, "WildfireFoam"));
        Assert.Equal(("WildfireFoam", 1, false), f.Order(station));
        f.Call(source, "GiveExisting", f.Amount(1));
        Assert.Equal(("Water", 11, FoamFallback: true), f.Order(station));
    }

    [Fact]
    public void AnEmptyStationKeepsOrderingWaterUntilItsEntireTargetIsOnTheWay()
    {
        using var f = new Fixture();
        var (station, tank) = f.CreateInventory(Station);
        f.Call(f.District, "Add", tank);
        f.Call(station, "SetReserveTarget", 5);

        f.Call(tank, "ReserveCapacity", f.Amount(4));
        Assert.Equal(("Water", 1, false), f.Order(station));

        f.Call(tank, "ReserveCapacity", f.Amount(1));
        Assert.Equal(("WildfireFoam", 4, false), f.Order(station));
        Assert.Equal(("Water", 0, false), f.Order(station, allowFoam: false));

        f.Call(tank, "GiveExisting", f.Amount(1, "WildfireFoam"));
        Assert.Equal(("WildfireFoam", 3, false), f.Order(station));
        f.Call(tank, "ReserveCapacity", f.Amount(3, "WildfireFoam"));
        Assert.Equal(("WildfireFoam", 0, false), f.Order(station));
    }

    [Fact]
    public void MistOperatorCanClaimOnlyTheLastUnitAboveTheDistrictReserve()
    {
        using var f = new Fixture();
        var (tower, tank) = f.CreateInventory(Tower);
        var (first, _) = f.BellWithWater(3);
        var (second, _) = f.BellWithWater(3);
        f.Call(tower, "SetReserve", 5);
        Assert.Equal(1, f.Call(tower, "Surplus", 4));
        Assert.False((bool)f.Get(tower, "Holding")!);

        var (canFetch, reserver) = f.Operator(tank);
        Assert.True(canFetch());
        f.Call(reserver, "ReserveExactStockAmount", second, f.Amount(1));
        Assert.False(canFetch());
        Assert.Equal(0, f.Call(tower, "Surplus", 4));
        Assert.True((bool)f.Get(tower, "Holding")!);
        Assert.Equal(3, f.Call(second, "AmountInStock", "Water"));

        f.Call(reserver, "ReserveCapacity", tank, f.Amount(1));
        f.Call(tower, "SetReserve", 2);
        Assert.Equal(1, f.Call(tank, "ReservedCapacity", "Water"));
        Assert.Equal(2, f.Call(tower, "Surplus", 2));
        Assert.Equal(3, f.Call(tower, "Surplus", 4));
        Assert.Equal(3, f.Call(first, "UnreservedAmountInStock", "Water"));
    }

    [Fact]
    public void MistReserveExcludesWaterInABellClosedByFire()
    {
        using var f = new Fixture();
        var (tower, _) = f.CreateInventory(Tower);
        var (open, _) = f.BellWithWater(2);
        var (closed, blockable) = f.BellWithWater(3);
        int Surplus() => (int)f.Call(tower, "Surplus", 4)!;
        f.Call(tower, "SetReserve", 2);
        Assert.Equal(3, Surplus());
        var fire = new object();
        f.Call(blockable, "Block", fire);
        Assert.Equal(3, f.Call(closed, "AmountInStock", "Water"));
        Assert.Equal(0, Surplus());
        Assert.True((bool)f.Get(tower, "Holding")!);

        f.Call(blockable, "Unblock", fire);
        Assert.False((bool)f.Get(tower, "Holding")!);
        f.Call(tower, "SetReserve", 0);
        Assert.Equal(4, Surplus());
        f.Call(tower, "SetReserve", 2);
        f.Call(open, "ReserveStock", f.Amount(1));
        Assert.Equal(2, Surplus());
    }

    // Actual native initializer, component cache, registry and picker methods over supplied managed
    // component state. No GameObject, navigation path, complete lifecycle or live hauling is claimed.
    private sealed class Fixture : IDisposable
    {
        private readonly NativeManagedTestContext _native = new();
        private readonly Assembly _mod;
        private readonly object _factory;
        private readonly List<object> _emptying = new();
        internal object District { get; }
        internal object? Emptiable { get; private set; }
        internal object? Blockable { get; private set; }
        internal Fixture()
        {
            _mod = _native.LoadMod();
            _factory = Activator.CreateInstance(T("Timberborn.InventorySystem", "InventoryInitializerFactory"), new object?[] { null })!;
            District = RuntimeHelpers.GetUninitializedObject(T("Timberborn.InventorySystem", "DistrictInventoryRegistry"));
            var registry = Activator.CreateInstance(T("Timberborn.InventorySystem", "InventoryRegistry"),
                ReadOnly(typeof(string), new List<string> { "Water", "WildfireFoam", "WildfireSoap" }))!;
            Set(District, "_publicInventoryRegistry", registry);
        }
        internal Type T(string assembly, string name) => _native.LoadNative(assembly).GetType(assembly + "." + name)!;
        private Type Mod(string name) => _mod.GetType(name)!;
        internal object Amount(int amount, string good = "Water") => Activator.CreateInstance(T("Timberborn.Goods", "GoodAmount"), good, amount)!;
        private object BareInventory()
        {
            var inventory = RuntimeHelpers.GetUninitializedObject(T("Timberborn.InventorySystem", "Inventory"));
            foreach (string field in new[] { "_storage", "_reservedStock", "_reservedCapacity" })
                Set(inventory, field, Activator.CreateInstance(T("Timberborn.Goods", "GoodRegistry"))!);
            Set(inventory, "_allowedGoods", Activator.CreateInstance(T("Timberborn.Goods", "StorableGoodRegistry"))!);
            return inventory;
        }
        internal (string Good, int Missing, bool FoamFallback) Order(object station, bool allowFoam = true)
        {
            var order = Call(station, "NextOrder", allowFoam)!;
            var request = Get(order, "Request")!;
            return ((string)Get(request, "GoodId")!, (int)Get(request, "Amount")!,
                (bool)Get(order, "FoamFallback")!);
        }

        private object DistrictBuilding()
        {
            var center = RuntimeHelpers.GetUninitializedObject(T("Timberborn.GameDistricts", "DistrictCenter"));
            Cache([center, District]);
            var building = RuntimeHelpers.GetUninitializedObject(T("Timberborn.GameDistricts", "DistrictBuilding"));
            Set(building, "<District>k__BackingField", center);
            return building;
        }
        internal (object Inventory, object Blockable) BellWithWater(int amount)
        {
            var inventory = BareInventory();
            var bell = RuntimeHelpers.GetUninitializedObject(Mod("Wildfire.Timberborn.FireBell.FireBellStation"));
            var blockable = Activator.CreateInstance(T("Timberborn.BlockingSystem", "BlockableObject"))!;
            Cache([bell, inventory, blockable, Activator.CreateInstance(T("Timberborn.InventorySystem", "Inventories"))!]);
            var init = Activator.CreateInstance(Mod("Wildfire.Timberborn.FireBell.FireBellReturnsInitializer"), _factory)!;
            Call(init, "Initialize", bell, inventory);
            SetBase(inventory, "<Enabled>k__BackingField", true);
            Call(inventory, "GiveExisting", Amount(amount));
            Call(District, "Add", inventory);
            return (inventory, blockable);
        }
        internal (Func<bool> CanFetch, object Reserver) Operator(object inventory)
        {
            var agent = RuntimeHelpers.GetUninitializedObject(T("Timberborn.BehaviorSystem", "BehaviorAgent"));
            var carrier = RuntimeHelpers.GetUninitializedObject(T("Timberborn.Carrying", "GoodCarrier"));
            var reserver = RuntimeHelpers.GetUninitializedObject(T("Timberborn.InventorySystem", "GoodReserver"));
            Cache([agent, carrier, reserver]);
            var canFetch = Mod("Wildfire.Timberborn.FireResponse.ResponseWorkplace")
                .GetMethod("CanFetchSupplies", BindingFlags.Static | BindingFlags.NonPublic)!;
            return (() => (bool)canFetch.Invoke(null, [agent, inventory])!, reserver);
        }
        internal object Inventory(string type, bool includeValidator = true) =>
            CreateInventory(type, includeValidator).Inventory;
        internal (object Owner, object Inventory) CreateInventory(string type, bool includeValidator = true)
        {
            var inventory = BareInventory();
            var owner = RuntimeHelpers.GetUninitializedObject(Mod("Wildfire.Timberborn." + type));
            var components = new List<object> { inventory, owner, Activator.CreateInstance(T("Timberborn.InventorySystem", "Inventories"))! };
            if (type is Station or Tower) components.Add(DistrictBuilding());
            if (type != Equipment)
            {
                Blockable = Activator.CreateInstance(T("Timberborn.BlockingSystem", "BlockableObject"))!;
                components.Add(Blockable);
            }
            if (includeValidator)
            {
                Emptiable = RuntimeHelpers.GetUninitializedObject(T("Timberborn.Emptying", "Emptiable"));
                components.Add(Emptiable);
                foreach (string name in new[] { "EmptyInventoriesWorkplaceBehavior", "RemoveUnwantedStockWorkplaceBehavior", "EmptiableHaulBehaviorProvider", "UnwantedStockHaulBehaviorProvider" })
                    _emptying.Add(RuntimeHelpers.GetUninitializedObject(T("Timberborn.Emptying", name)));
                components.AddRange(_emptying);
            }
            Cache(components);
            var initializerType = type == Tower ? "Mist.MistTankInitializer" : type + "InventoryInitializer";
            var initializer = Activator.CreateInstance(Mod("Wildfire.Timberborn." + initializerType), _factory)!;
            Call(initializer, "Initialize", owner, inventory);
            SetBase(inventory, "<Enabled>k__BackingField", true);
            if (Emptiable is not null) SetBase(Emptiable, "<Enabled>k__BackingField", true);
            return (owner, inventory);
        }
        internal (object Dish, Func<float?> Weight, Func<int> Incoming) Shower()
        {
            var initializer = Activator.CreateInstance(Mod("Wildfire.Timberborn.Ash.SoapDishInitializer"), _factory)!;
            var module = Activator.CreateInstance(Mod("Wildfire.Timberborn.Soap.SoapDishModule"), initializer)!;
            var types = TemplateTypes(module, "Shower.Folktails", "Soap.WildfireSoapDishSpec");
            Type Member(Type expected)
            {
                Assert.Contains(expected, types);
                return Assert.Single(types, type => type == expected);
            }
            var owner = RuntimeHelpers.GetUninitializedObject(Member(Mod("Wildfire.Timberborn.Ash.SoapDish")));
            var fetch = RuntimeHelpers.GetUninitializedObject(Member(T("Timberborn.Workshops", "FillInputWorkplaceBehavior")));
            var provider = Activator.CreateInstance(Member(T("Timberborn.Workshops", "FillInputHaulBehaviorProvider")),
                Activator.CreateInstance(T("Timberborn.InventorySystem", "InventoryFillCalculator")))!;
            Blockable = Activator.CreateInstance(Member(T("Timberborn.BlockingSystem", "BlockableObject")))!;
            Emptiable = RuntimeHelpers.GetUninitializedObject(Member(T("Timberborn.Emptying", "Emptiable")));
            var inventory = BareInventory();
            Cache([owner, fetch, provider, Blockable, Emptiable, inventory,
                Activator.CreateInstance(T("Timberborn.InventorySystem", "Inventories"))!]);
            Call(initializer, "Initialize", owner, inventory);
            SetBase(Emptiable, "<Enabled>k__BackingField", true);
            SetBase(inventory, "<Enabled>k__BackingField", true);
            // Notify the real native Inventories list without starting district assignment.
            var enabled = (EventHandler)inventory.GetType().GetField("InventoryEnabled", Flags)!.GetValue(inventory)!;
            enabled(inventory, EventArgs.Empty);
            Call(fetch, "Awake");
            Call(provider, "Awake");

            var jobList = typeof(List<>).MakeGenericType(T("Timberborn.Hauling", "WeightedBehavior"));
            float? Weight()
            {
                var jobs = (IList)Activator.CreateInstance(jobList)!;
                Call(provider, "GetWeightedBehaviors", jobs);
                if (jobs.Count == 0) return null;
                var job = Assert.Single(jobs.Cast<object>());
                Assert.Same(fetch, Get(job, "WorkplaceBehavior"));
                return (float)Get(job, "Weight")!;
            }
            return (inventory, Weight, () => (int)Get(owner, "IncomingBars")!);
        }

        internal Type[] StationTemplateTypes()
        {
            var provider = Activator.CreateInstance(Mod("Wildfire.Timberborn.Runtime.WildfireConfigurator+WardenTemplateModuleProvider"),
                Flags, null, new object?[] { null, null }, null)!;
            return TemplateTypes(provider, "Wildfire.WardenStation.IronTeeth", "FireResponse.WildfireWardenStationSpec");
        }

        private Type[] TemplateTypes(object provider, string template, string spec)
        {
            var building = RuntimeHelpers.GetUninitializedObject(T("Timberborn.Buildings", "BuildingsConfigurator"));
            var modules = Array.CreateInstance(T("Timberborn.TemplateInstantiation", "TemplateModule"), 3);
            modules.SetValue(Call(provider, "Get"), 0);
            modules.SetValue(Call(building, "ProvideTemplateModule"), 1);
            modules.SetValue(Call(RuntimeHelpers.GetUninitializedObject(T("Timberborn.Emptying", "EmptyingConfigurator")), "ProvideTemplateModule"), 2);
            var factory = Activator.CreateInstance(T("Timberborn.TemplateInstantiation", "TemplateInstantiatorProvider"), null, null, modules)!;
            var instantiator = Call(factory, "Get")!;
            var specs = Array.CreateInstance(T("Timberborn.BlueprintSystem", "ComponentSpec"), 2);
            specs.SetValue(Activator.CreateInstance(Mod("Wildfire.Timberborn." + spec)), 0);
            specs.SetValue(Activator.CreateInstance(T("Timberborn.Buildings", "BuildingSpec")), 1);
            var blueprintType = T("Timberborn.BlueprintSystem", "Blueprint");
            var children = typeof(System.Collections.Immutable.ImmutableArray<>).MakeGenericType(blueprintType).GetField("Empty")!.GetValue(null);
            var blueprint = Activator.CreateInstance(blueprintType, template, specs, children)!;
            object?[] args = [blueprint, null, null];
            instantiator.GetType().GetMethod("GetInstanceComponents", Flags)!.Invoke(instantiator, args);
            return ((IEnumerable)args[2]!).Cast<Type>().ToArray();
        }
        internal void VerifyHaulProviders()
        {
            foreach (var component in _emptying) Call(component, "Awake");
            Assert.Same(_emptying[0], _emptying[2].GetType().GetField("_emptyInventoriesWorkplaceBehavior", Flags)!.GetValue(_emptying[2]));
            Assert.Same(_emptying[1], _emptying[3].GetType().GetField("_removeUnwantedStockWorkplaceBehavior", Flags)!.GetValue(_emptying[3]));
        }
        internal object[] Capacity(string good = "Water")
        {
            var values = Call(District, "ActiveInventoriesWithCapacity", good)!;
            var iterator = Call(values, "GetEnumerator")!;
            var result = new List<object>();
            while ((bool)Call(iterator, "MoveNext")!) result.Add(Get(iterator, "Current")!);
            return result.ToArray();
        }
        internal bool IsTaking(object inventory, string good = "Water") => (bool)T("Timberborn.InventorySystem", "DistrictInventoryPicker")
            .GetMethod("InventoryIsTaking", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [inventory, Amount(1, good)])!;
        private void Cache(List<object> components) => _native.AttachComponents(components,
            T("Timberborn.InventorySystem", "IInventoryValidator"), T("Timberborn.BlockingSystem", "BlockableObject"));
        private object ReadOnly(Type element, object list) => Activator.CreateInstance(T("Timberborn.Common", "ReadOnlyList`1").MakeGenericType(element), Flags, null, [list], null)!;
        private void SetBase(object owner, string field, object value) => T("Timberborn.BaseComponentSystem", "BaseComponent").GetField(field, Flags)!.SetValue(owner, value);
        internal void Set(object owner, string field, object? value) => owner.GetType().GetField(field, Flags)!.SetValue(owner, value);
        internal object? Get(object owner, string property) => owner.GetType().GetProperty(property, Flags)!.GetValue(owner);
        internal object? Call(object owner, string method, params object?[] args) => owner.GetType().GetMethods(Flags | BindingFlags.Static)
            .Single(m => m.Name == method && m.GetParameters().Length == args.Length && m.GetParameters().Select((p, i) => args[i] is null || p.ParameterType.IsInstanceOfType(args[i])).All(x => x)).Invoke(owner, args);
        private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        public void Dispose() => _native.Dispose();
    }
}
