using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeInventoryDiscoveryTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void NativeCachedRoleLookupRejectsMultiplicityInsteadOfChoosingTheFirst(int count)
    {
        using var native = new NativeManagedTestContext();
        var assembly = native.LoadNative("Timberborn.BaseComponentSystem");
        var roleType = native.LoadNative("Timberborn.GoodStackSystem").GetType("Timberborn.GoodStackSystem.GoodStack")!;
        var cache = RuntimeHelpers.GetUninitializedObject(assembly.GetType("Timberborn.BaseComponentSystem.ComponentCache")!);
        var roles = Enumerable.Range(0, count).Select(_ => RuntimeHelpers.GetUninitializedObject(roleType)).ToList();
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        cache.GetType().GetField("_components", flags)!.SetValue(cache, roles);
        var indices = Activator.CreateInstance(assembly.GetType("Timberborn.BaseComponentSystem.TypeIndexMap")!)!;
        var map = (IDictionary)indices.GetType().GetField("_typeIndex", flags)!.GetValue(indices)!;
        map.Add(roleType, count switch { 0 => null, 1 => 0, _ => new List<int> { 0, 1 } });
        cache.GetType().GetField("_typeIndexMap", flags)!.SetValue(cache, indices);
        var lookup = cache.GetType().GetMethod("GetCachedComponent")!.MakeGenericMethod(roleType);
        if (count == 2)
        {
            var failure = Assert.Throws<TargetInvocationException>(() => lookup.Invoke(cache, null));
            // The native duplicate gate formats its error with a Unity object name, which
            // this managed-only cache has no engine instance to supply. Prove that gate.
            Assert.Contains("GetMoreThenOneErrorMessage", failure.GetBaseException().StackTrace);
        }
        else Assert.Same(count == 0 ? null : roles[0], lookup.Invoke(cache, null));
    }

    [Fact]
    public void RetainedConstructionInventoryIsASeparateDeclaredRole()
    {
        using var f = new Fixture();
        f.Native.InitializeNamedInventory("ConstructionSite");
        var site = RuntimeHelpers.GetUninitializedObject(f.Native.T("Timberborn.ConstructionSites", "ConstructionSite"));
        f.Native.Call(site, "InitializeInventory", f.Inventory);
        var warehouse = f.InventoryNamed("Stockpile");
        var result = f.Validate([f.Inventory, warehouse],
            [("ConstructionSite", f.Native.Property(site, "Inventory")), ("Stockpile", warehouse)]);
        Assert.Equal(new[] { "Stockpile", "ConstructionSite" }, f.Names(result));
        Assert.Equal(false, f.Native.Property(f.Inventory, "Enabled"));
        Assert.Equal(0, f.Native.Physical);
        Assert.Equal(7, (int)TimberbornNativeInventoryRole.ConstructionSite);
        TimberbornInventoryDeclarationCapture.RequireMaterialSupport(
            TimberbornInitialBodyShape.Structure, [new(TimberbornNativeInventoryRole.ConstructionSite, "ConstructionSite")]);
    }

    [Fact]
    public void PodNutrientsBelongToTheActualPodAndStaySeparateFromConstruction()
    {
        using var f = new Fixture();
        f.Native.InitializeNamedInventory("BreedingPod");
        var pod = RuntimeHelpers.GetUninitializedObject(f.Native.T("Timberborn.Reproduction", "BreedingPod"));
        f.Native.Call(pod, "InitializeInventory", f.Inventory);
        var site = f.InventoryNamed("ConstructionSite");
        var result = f.Validate([f.Inventory, site],
            [("ConstructionSite", site), ("BreedingPod", f.Native.Property(pod, "Inventory"))]);
        Assert.Equal(new[] { "ConstructionSite", "BreedingPod" }, f.Names(result));
        Assert.Equal(8, (int)TimberbornNativeInventoryRole.BreedingPod);
    }

    [Fact]
    public void EngineFuelBelongsToTheNativeConsumerAndStaysSeparateFromConstruction()
    {
        using var f = new Fixture();
        const string name = "GoodConsumingBuilding";
        f.Native.InitializeNamedInventory(name);
        var engine = RuntimeHelpers.GetUninitializedObject(f.Native.T("Timberborn.GoodConsumingBuildingSystem", name));
        f.Native.Call(engine, "InitializeInventory", f.Inventory);
        var site = f.InventoryNamed("ConstructionSite");
        var result = f.Validate([f.Inventory, site],
            [("ConstructionSite", site), (name, f.Native.Property(engine, "Inventory"))]);
        Assert.Equal(new[] { "ConstructionSite", name }, f.Names(result));
        var fuel = new TimberbornInventoryDeclaration(TimberbornNativeInventoryRole.GoodConsumingBuilding, name);
        Assert.Equal(10, (int)fuel.Role);
        Assert.False(fuel.IsConstructionStock);
        TimberbornInventoryDeclarationCapture.RequireMaterialSupport(TimberbornInitialBodyShape.Structure,
            [new(TimberbornNativeInventoryRole.ConstructionSite, "ConstructionSite"), fuel]);
    }

    [Fact]
    public void ReturnedBucketsAreOrdinaryPhysicalStockSeparateFromBellConstruction()
    {
        using var f = new Fixture();
        const string name = "Wildfire.BucketReturns";
        f.Native.InitializeNamedInventory(name);
        var site = f.InventoryNamed("ConstructionSite");
        var result = f.Validate([f.Inventory, site],
            [("ConstructionSite", site), ("BucketReturns", f.Inventory)]);
        Assert.Equal(new[] { "ConstructionSite", name }, f.Names(result));
        var returns = new TimberbornInventoryDeclaration(TimberbornNativeInventoryRole.BucketReturns, name);
        Assert.False(returns.IsConstructionStock);
        TimberbornInventoryDeclarationCapture.RequireMaterialSupport(TimberbornInitialBodyShape.Structure,
            [new(TimberbornNativeInventoryRole.ConstructionSite, "ConstructionSite"), returns]);
    }

    [Fact]
    public void GathererFruitAndSimulatedAshHaveSeparateDeclaredOutputs()
    {
        using var f = new Fixture();
        f.Native.InitializeNamedInventory("SimpleOutputInventory");
        var ash = f.InventoryNamed("Wildfire.FertileAshOutput");
        var result = f.Validate([f.Inventory, ash], [("SimpleOutput", f.Inventory), ("FertileAshOutput", ash)]);
        Assert.Equal(new[] { "SimpleOutputInventory", "Wildfire.FertileAshOutput" }, f.Names(result));
        Assert.Equal(6, (int)TimberbornNativeInventoryRole.FertileAshOutput);
    }

    [Fact]
    public void DormantActualGoodStackAndEmptyManufactoryRemainDeclaredWithoutStockReads()
    {
        using var f = new Fixture();
        f.Native.InitializeNamedInventory("GoodStack");
        var stack = RuntimeHelpers.GetUninitializedObject(f.Native.T("Timberborn.GoodStackSystem", "GoodStack"));
        f.Native.Call(stack, "InitializeInventory", f.Inventory);
        var second = f.InventoryNamed("Manufactory"); // No stock registries: reading quantity would fail.
        var result = f.Validate([f.Inventory, second], [("Manufactory", second), ("GoodStack", f.Native.Property(stack, "Inventory"))]);
        Assert.Equal(new[] { "GoodStack", "Manufactory" }, f.Names(result));
        Assert.Equal(false, f.Native.Property(f.Inventory, "Enabled"));
        Assert.Equal(0, f.Native.Physical);
        Assert.Throws<NotSupportedException>(() => ((IList)result).Clear());
        NativeInventoryRoleFixture.Set(second, "<ComponentName>k__BackingField", "changed later");
        Assert.Equal(new[] { "GoodStack", "Manufactory" }, f.Names(result));
    }

    [Fact]
    public void ActualDisabledEmptyStationInventoryRetainsItsExactNameAndRejectsAlias()
    {
        using var f = new Fixture();
        f.Native.InitializeNamedInventory("Station.ActualName");
        var type = f.Native.Stock.Resources.GetType().Assembly.GetType("Wildfire.Timberborn.FireResponse.WardenStation")!;
        var station = RuntimeHelpers.GetUninitializedObject(type);
        f.Native.Call(station, "InitializeInventory", f.Inventory);
        var owned = f.Native.Property(station, "Inventory");
        var result = f.Validate([f.Inventory], [("WardenStation", owned)]);
        Assert.Equal(new[] { "Station.ActualName" }, f.Names(result));
        Assert.Equal(false, f.Native.Property(f.Inventory, "Enabled"));
        Assert.Equal(0, f.Native.Physical);
        var output = f.Native.Role("SimpleOutput");
        var error = Assert.Throws<TargetInvocationException>(() => f.Validate([f.Inventory],
            [("WardenStation", owned), ("SimpleOutput", f.Native.Property(output, "Inventory"))]));
        Assert.Contains("aliased", error.GetBaseException().Message);
        Assert.Equal(5, (int)TimberbornNativeInventoryRole.WardenStation);
        Assert.Equal(4, (int)TimberbornNativeInventoryRole.RecoveredGoodStack);
    }

    [Fact]
    public void ActualRoleInitializerAliasIsRejectedBeforeReturningAnyBindings()
    {
        using var f = new Fixture();
        var manufactory = f.Native.Role("Manufactory"); var output = f.Native.Role("SimpleOutput");
        var error = Assert.Throws<TargetInvocationException>(() => f.Validate([f.Inventory],
            [("Manufactory", f.Native.Property(manufactory, "Inventory")), ("SimpleOutput", f.Native.Property(output, "Inventory"))]));
        Assert.Contains("aliased", error.GetBaseException().Message);
        Assert.Equal(0, f.Native.Physical);
    }

    [Theory]
    [InlineData("duplicate-name")]
    [InlineData("duplicate-role")]
    [InlineData("missing")]
    [InlineData("foreign")]
    [InlineData("unclaimed")]
    [InlineData("repeated-component")]
    [InlineData("blank-name")]
    public void AmbiguousOrIncompleteNativeTopologyRejects(string scenario)
    {
        using var f = new Fixture();
        var other = f.InventoryNamed(scenario == "duplicate-name" ? "first" : "second");
        object[] inventories = [f.Inventory, other];
        (string Role, object? Inventory)[] claims = [("GoodStack", f.Inventory), ("Manufactory", other)];
        switch (scenario)
        {
            case "duplicate-role": claims[1] = ("GoodStack", other); break;
            case "missing": claims[1] = ("Manufactory", null); break;
            case "foreign": claims[1] = ("Manufactory", f.InventoryNamed("foreign")); break;
            case "unclaimed": claims = [("GoodStack", f.Inventory)]; break;
            case "repeated-component": inventories = [f.Inventory, f.Inventory]; claims = [("GoodStack", f.Inventory)]; break;
            case "blank-name": NativeInventoryRoleFixture.Set(other, "<ComponentName>k__BackingField", " "); break;
        }
        Assert.Throws<TargetInvocationException>(() => f.Validate(inventories, claims));
        Assert.Equal(0, f.Native.Physical);
    }

    [Fact]
    public void IdentityIsExactNativeRoleAndNameAndRejectsUnknownRole()
    {
        Assert.Equal(new TimberbornInventoryDeclaration(TimberbornNativeInventoryRole.Manufactory, "Manufactory"),
            new TimberbornInventoryDeclaration(TimberbornNativeInventoryRole.Manufactory, "Manufactory"));
        Assert.NotEqual(new TimberbornInventoryDeclaration(TimberbornNativeInventoryRole.GoodStack, "GoodStack"),
            new TimberbornInventoryDeclaration(TimberbornNativeInventoryRole.RecoveredGoodStack, "GoodStack"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TimberbornInventoryDeclaration((TimberbornNativeInventoryRole)999, "good"));
    }

    [Theory]
    [InlineData("Stockpiles", "Stockpile", "Stockpile")]
    [InlineData("Workshops", "Manufactory", "Manufactory")]
    [InlineData("SimpleOutputBuildings", "SimpleOutputInventory", "SimpleOutput")]
    public void WorkingStockMustKeepItsRoleNameAndReferenceSeparateFromTheSite(string assembly, string type, string role)
    {
        using var f = new Fixture();
        var site = f.InventoryNamed("site");
        object First(string claim) => ((IEnumerable)f.Validate([site, f.Inventory],
            [("ConstructionSite", site), (claim, f.Inventory)])).Cast<object>().First();
        var store = First(role);
        var component = RuntimeHelpers.GetUninitializedObject(f.Native.T("Timberborn." + assembly, type));
        var provider = store.GetType().Assembly.GetType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider")!;
        var compare = provider.GetMethod("MatchesStore", BindingFlags.NonPublic | BindingFlags.Static)!;
        bool Matches(object binding) => (bool)compare.Invoke(null, [component, binding])!;
        void Bind(object inventory) => NativeInventoryRoleFixture.Set(component, "<Inventory>k__BackingField", inventory);

        Bind(f.Inventory);
        Assert.True(Matches(store));
        Assert.False(Matches(First(role == "Stockpile" ? "Manufactory" : "Stockpile")));
        Assert.False(Matches(First("GoodStack")));
        Bind(site);
        Assert.False(Matches(store));
        Bind(f.InventoryNamed("first"));
        Assert.False(Matches(store));
        Bind(f.Inventory);
        NativeInventoryRoleFixture.Set(f.Inventory, "<ComponentName>k__BackingField", "renamed");
        Assert.False(Matches(store));
    }

    [Fact]
    public void UnchangedComponentsCannotHideAReboundOrRenamedInventory()
    {
        using var f = new Fixture();
        var site = f.InventoryNamed("site");
        var bindings = f.Validate([site, f.Inventory], [("ConstructionSite", site), ("Stockpile", f.Inventory)]);
        var stockpile = ((IEnumerable)bindings).Cast<object>().First();
        var matches = stockpile.GetType().GetMethod("Matches", BindingFlags.Instance | BindingFlags.NonPublic)!;
        bool Accepts(object? current) => (bool)matches.Invoke(stockpile, [current])!;

        Assert.True(Accepts(f.Inventory));
        Assert.False(Accepts(null));
        Assert.False(Accepts(site));
        Assert.False(Accepts(f.InventoryNamed("first")));
        NativeInventoryRoleFixture.Set(f.Inventory, "<ComponentName>k__BackingField", "changed");
        Assert.False(Accepts(f.Inventory));
    }

    [Fact]
    public void DirectBindingReadAcceptsOrderingButRejectsChangedNativeIdentityNameAndRole()
    {
        using var f = new Fixture();
        var other = f.InventoryNamed("second");
        var bindings = f.Validate([f.Inventory, other], [("GoodStack", f.Inventory), ("Manufactory", other)]);
        Assert.True(f.MatchesComponents([other, f.Inventory], bindings));
        Assert.True(f.MatchesRole("GoodStack", f.Inventory, bindings));
        Assert.False(f.MatchesRole("GoodStack", other, bindings));
        Assert.False(f.MatchesRole("Stockpile", f.Inventory, bindings));
        Assert.False(f.MatchesComponents([f.Inventory], bindings));
        Assert.False(f.MatchesComponents([f.Inventory, f.Inventory], bindings));
        Assert.False(f.MatchesComponents([f.Inventory, f.InventoryNamed("second")], bindings));
        NativeInventoryRoleFixture.Set(other, "<ComponentName>k__BackingField", "changed");
        Assert.False(f.MatchesComponents([f.Inventory, other], bindings));
        NativeInventoryRoleFixture.Set(other, "<ComponentName>k__BackingField", "second");
        Assert.True(f.MatchesComponents([f.Inventory, other], bindings));
        Assert.Equal(0, f.Native.Physical); // No stock was read or moved to compare declarations.
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly NativeInventoryRoleFixture Native = new(input: true);
        internal object Inventory => Native.Inventory;
        private readonly Type _helper, _claim, _role;
        internal Fixture()
        {
            var mod = Native.Stock.Resources.GetType().Assembly;
            _helper = mod.GetType("Wildfire.Timberborn.Runtime.TimberbornNativeInventoryRoles")!;
            _claim = _helper.GetNestedType("Claim", BindingFlags.NonPublic)!;
            _role = mod.GetType("Wildfire.Timberborn.Mapping.TimberbornNativeInventoryRole")!;
            NativeInventoryRoleFixture.Set(Inventory, "<ComponentName>k__BackingField", "first");
        }
        internal object InventoryNamed(string name)
        {
            var value = RuntimeHelpers.GetUninitializedObject(Inventory.GetType());
            NativeInventoryRoleFixture.Set(value, "<ComponentName>k__BackingField", name); return value;
        }
        internal object Validate(object[] inventories, (string Role, object? Inventory)[] claims)
        {
            var components = Array.CreateInstance(Inventory.GetType(), inventories.Length);
            for (int i = 0; i < inventories.Length; ++i) components.SetValue(inventories[i], i);
            var roles = Array.CreateInstance(_claim, claims.Length);
            for (int i = 0; i < claims.Length; ++i)
                roles.SetValue(Activator.CreateInstance(_claim, Enum.Parse(_role, claims[i].Role), claims[i].Inventory), i);
            return _helper.GetMethod("ValidateClaims", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [components, roles])!;
        }
        internal bool MatchesComponents(object[] inventories, object expected)
        {
            var components = Array.CreateInstance(Inventory.GetType(), inventories.Length);
            for (int i = 0; i < inventories.Length; i++) components.SetValue(inventories[i], i);
            return (bool)_helper.GetMethod("MatchesInventoryComponents", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [components, expected])!;
        }
        internal bool MatchesRole(string role, object inventory, object expected) =>
            (bool)_helper.GetMethod("MatchesRole", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [Enum.Parse(_role, role), inventory, expected])!;
        internal string[] Names(object result) => ((IEnumerable)result).Cast<object>()
            .Select(binding => (string)Native.Property(Native.Property(binding, "Declaration")!, "ComponentName")!).ToArray();
        public void Dispose() => Native.Dispose();
    }
}
