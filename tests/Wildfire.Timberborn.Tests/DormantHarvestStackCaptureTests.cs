using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class DormantHarvestStackCaptureTests
{
    [Theory]
    [InlineData("Pine", "Tree")]
    [InlineData("Carrot", "Crop")]
    [InlineData("BlueberryBush", "Vegetation")]
    [InlineData("GoodStack.ModGood", "GoodStack")]
    public void ActualNativeComponentLookupDoesNotReplacePlantIdentityWithHarvestCapability(string name, string expected)
    {
        using var native = new NativeManagedTestContext();
        var components = native.LoadNative("Timberborn.BaseComponentSystem");
        var entity = RuntimeHelpers.GetUninitializedObject(native.LoadNative("Timberborn.EntitySystem").GetType("Timberborn.EntitySystem.EntityComponent")!);
        var stack = RuntimeHelpers.GetUninitializedObject(native.LoadNative("Timberborn.GoodStackSystem").GetType("Timberborn.GoodStackSystem.GoodStack")!);
        var cache = RuntimeHelpers.GetUninitializedObject(components.GetType("Timberborn.BaseComponentSystem.ComponentCache")!);
        Set(cache, "_components", new List<object> { entity, stack });
        var typeIndices = Activator.CreateInstance(components.GetType("Timberborn.BaseComponentSystem.TypeIndexMap")!)!;
        var lookup = (System.Collections.IDictionary)typeIndices.GetType().GetField("_typeIndex", Flags)!.GetValue(typeIndices)!;
        foreach (var (assembly, type) in new[] { ("Timberborn.Stockpiles", "Timberborn.Stockpiles.Stockpile"),
            ("Timberborn.RecoveredGoodSystem", "Timberborn.RecoveredGoodSystem.RecoveredGoodStack"),
            ("Timberborn.Buildings", "Timberborn.Buildings.Building"), ("Timberborn.Forestry", "Timberborn.Forestry.TreeComponent") })
            lookup.Add(native.LoadNative(assembly).GetType(type)!, null);
        lookup.Add(stack.GetType(), 1);
        Set(cache, "_typeIndexMap", typeIndices);
        components.GetType("Timberborn.BaseComponentSystem.BaseComponent")!.GetField("_componentCache", Flags)!.SetValue(entity, cache);
        var helper = native.LoadMod().GetType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider")!;
        Assert.Equal(expected, helper.GetMethod("Shape", Flags | BindingFlags.Static)!.Invoke(null, [entity, name])!.ToString());
        // Native cached type lookup is real; no Unity GameObject/liveness is claimed.
    }

    [Theory]
    [InlineData("GoodStack", false, false, false)]
    [InlineData("GoodStack", false, true, true)]
    [InlineData("GoodStack", true, false, true)]
    [InlineData("Stockpile", false, false, true)]
    [InlineData("SimpleOutput", false, false, true)]
    public void ActualInventoryStockRetainsDisabledPhysicalGoodsButOmitsEmptyDormantHarvestRole(
        string roleName, bool enabled, bool hasStock, bool included)
    {
        using var fixture = new NativeReservationFixture("Log");
        if (hasStock) fixture.Call(fixture.Inventory, "GiveExisting", fixture.Amount);
        if (!enabled) fixture.Disable();
        var (read, matches) = Bind(fixture, roleName);
        var materials = read();
        var capture = materials.SingleOrDefault();
        Assert.Equal(included, capture is not null);
        if (capture is not null)
        {
            Assert.Equal(enabled, capture.GetType().GetProperty("Enabled")!.GetValue(capture));
            var stock = ((IEnumerable)capture.GetType().GetProperty("Stock")!.GetValue(capture)!).Cast<object>().ToArray();
            Assert.Equal(hasStock ? 1 : 0, stock.Length);
        }
        Assert.Equal(hasStock ? 1 : 0, fixture.Call(fixture.Inventory, "AmountInStock", "Log"));
        Assert.True(matches(materials));
        fixture.Call(fixture.Inventory, "GiveExistingIgnoringCapacity", fixture.Amount);
        Assert.False(matches(materials));
    }

    [Fact]
    public void DormantStackCaptureDoesNotAllocateMaterialForEveryPlant()
    {
        using var fixture = new NativeReservationFixture("Log");
        fixture.Disable();
        var (capture, _) = Bind(fixture, "GoodStack");
        Assert.Empty(capture());

        long start = GC.GetAllocatedBytesForCurrentThread();
        int captured = 0;
        for (int i = 0; i < 1000; i++) captured += capture().Count;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.Equal(0, captured);
        Assert.True(allocated < 4096, $"Allocated {allocated} bytes capturing dormant stacks.");
    }

    [Fact]
    public void DisabledStackStillValidatesEmptyRowsAndCapturesNewStock()
    {
        using var fixture = new NativeReservationFixture("Log");
        fixture.Disable();
        var (capture, _) = Bind(fixture, "GoodStack");
        var storage = NativeInventoryRoleFixture.GetField(fixture.Inventory, "_storage");
        var rows = (IList)NativeInventoryRoleFixture.GetField(storage, "_registry");
        object Amount(string id, int n) => Activator.CreateInstance(fixture.Amount.GetType(), id, n)!;
        rows.Add(Amount("Log", 0));
        Assert.Empty(capture());
        rows[0] = Amount(" ", 0);
        Assert.Throws<ArgumentException>(() => capture());
        rows[0] = Amount("Log", -1);
        Assert.Throws<ArgumentException>(() => capture());
        rows[0] = fixture.Amount;
        Assert.Single(capture());
    }

    private static (Func<IReadOnlyList<object>> Capture, Func<IReadOnlyList<object>, bool> Matches)
        Bind(NativeReservationFixture fixture, string roleName)
    {
        var mod = fixture.Resources.GetType().Assembly;
        var role = Enum.Parse(mod.GetType("Wildfire.Timberborn.Mapping.TimberbornNativeInventoryRole")!, roleName);
        var helper = mod.GetType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider")!;
        var declaration = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Mapping.TimberbornInventoryDeclaration")!, role, "Native.Captured")!;
        var bindingType = mod.GetType("Wildfire.Timberborn.Runtime.TimberbornDeclaredInventory")!;
        var bindings = Array.CreateInstance(bindingType, 1);
        bindings.SetValue(Activator.CreateInstance(bindingType, declaration, fixture.Inventory), 0);
        var capture = helper.GetMethod("CaptureInventories", Flags | BindingFlags.Static)!;
        var compare = helper.GetMethod("SameInventoryMaterialReadings", Flags | BindingFlags.Static)!;
        // Exclude reflection from the allocation measurement.
        var read = Expression.Lambda<Func<IReadOnlyList<object>>>(
            Expression.Call(capture, Expression.Constant(bindings))).Compile();
        return (read, materials => (bool)compare.Invoke(null, [materials, bindings])!);
    }

    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Flags)!.SetValue(target, value);
}
