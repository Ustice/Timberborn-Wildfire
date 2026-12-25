using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class NativePhysicalInventoryCaptureTests
{
    [Fact]
    public void DistinctActualFactoryAndOutputStockRetainsSameGoodReservationsAndDisabledQuantity()
    {
        using var f = new Fixture();
        f.Native.Stock.Reserve(capacity: false); f.Native.Give(); f.Native.Stock.Disable();
        for (int i = 0; i < 3; ++i) f.Native.Call(f.Output, "GiveExistingIgnoringCapacity", f.Native.Stock.Amount);
        var captured = f.Capture(f.Discover());
        Assert.Equal(new[] { TimberbornNativeInventoryRole.SimpleOutput, TimberbornNativeInventoryRole.Manufactory }, captured.Select(v => v.Declaration.Role));
        Assert.Equal(new[] { "Native.Output", "Native.Factory" }, captured.Select(v => v.Declaration.ComponentName));
        Assert.Equal(new[] { 3, 2 }, captured.Select(v => v.Stock.Single().Amount));
        Assert.Equal(new[] { true, false }, captured.Select(v => v.Enabled));
        Assert.All(captured, v => Assert.Equal("Log", v.Stock.Single().ResourceId));
        Assert.Equal(2, f.Native.Physical); Assert.Equal(1, f.Native.Stock.Reserved(stock: true));
        Assert.Same(f.Native.Inventory, f.Native.Stock.ReservedInventory(capacity: false));
        Assert.Equal(3, f.Native.Call(f.Output, "AmountInStock", "Log")); Assert.Equal(0, f.Native.Consumption);
        // No Unity liveness assertion: actual native role initializers, topology validation and Stock getters.
    }

    [Theory]
    [InlineData("alias", "aliased")]
    [InlineData("name", "duplicate inventory component names")]
    [InlineData("foreign", "declared components")]
    public void InvalidCompleteClaimsRejectWithoutReadingBrokenStock(string change, string expected)
    {
        using var f = new Fixture();
        NativeInventoryRoleFixture.Set(f.Native.Inventory, "_storage", null);
        if (change == "alias") NativeInventoryRoleFixture.Set(f.OutputRole, "<Inventory>k__BackingField", f.Native.Inventory);
        if (change == "name") NativeInventoryRoleFixture.Set(f.Output, "<ComponentName>k__BackingField", "Native.Factory");
        var failure = Assert.Throws<TargetInvocationException>(() => f.Discover(change == "foreign"));
        Assert.Contains(expected, failure.GetBaseException().Message);
        // This executes production topology validation. Provider preflight-before-stock ordering is source-reviewed,
        // rather than faking a live Unity entity or adding a test-only stock-read callback to production.
    }

    [Fact]
    public void NativeCallbackChangesToOtherRoleInvalidateExactBindingAndCopiedPhysicalReadings()
    {
        using var f = new Fixture();
        f.Native.Give(); f.Native.Call(f.Output, "GiveExistingIgnoringCapacity", f.Native.Stock.Amount);
        var bindings = f.Discover(); var before = f.Capture(bindings);
        Assert.True(f.MatchesComponents(bindings));
        f.Native.On("InventoryChanged", () =>
        {
            NativeInventoryRoleFixture.Set(f.Output, "<ComponentName>k__BackingField", "Changed.Output");
            f.Native.Call(f.Output, "GiveExistingIgnoringCapacity", f.Native.Stock.Amount);
        });
        f.Native.Give(); // Actual native event; no stock is consumed by capture.
        var afterBindings = f.Discover(); var after = f.Capture(afterBindings);
        Assert.False(f.MatchesComponents(bindings));
        Assert.True(f.MatchesComponents(afterBindings));
        Assert.Equal("Native.Output", before[0].Declaration.ComponentName); Assert.Equal(1, before[0].Stock.Single().Amount);
        Assert.Equal("Changed.Output", after[0].Declaration.ComponentName); Assert.Equal(2, after[0].Stock.Single().Amount);
        Assert.Equal(0, f.Native.Consumption);
    }

    [Fact]
    public void FinalNativeStockReadIncludesReservationsAndRejectsChangedQuantityOrAvailability()
    {
        using var f = new Fixture();
        f.Native.Give();
        var bindings = f.Discover();
        var raw = f.CaptureRaw(bindings);
        var saved = raw[1];
        Assert.True(f.SameStock(saved, f.Native.Inventory));
        f.Native.Call(f.Native.Stock.Reserver, "ReserveExactStockAmount", f.Native.Inventory, f.Native.Stock.Amount);
        Assert.True(f.SameStock(saved, f.Native.Inventory)); // Reservation is not material loss.
        f.Native.Give();
        Assert.False(f.SameStock(saved, f.Native.Inventory));
        saved = f.CaptureRaw(bindings)[1];
        Assert.True(f.SameStock(saved, f.Native.Inventory));
        f.Native.Stock.Disable();
        Assert.False(f.SameStock(saved, f.Native.Inventory));
        saved = f.CaptureRaw(bindings)[1];
        Assert.True(f.SameStock(saved, f.Native.Inventory)); // Disabled physical stock remains material.
        Assert.Equal(2, f.Native.Physical);
        Assert.Equal(0, f.Native.Consumption);
    }

    [Fact]
    public void MixedStockMatchesByGoodEvenWhenNativeUpdatesChangeTheOrder()
    {
        using var f = new Fixture();
        var storage = NativeInventoryRoleFixture.GetField(f.Native.Inventory, "_storage");
        object Amount(string id, int n) => Activator.CreateInstance(f.Native.Stock.Amount.GetType(), id, n)!;
        object Add(string id, int n)
        {
            var amount = Amount(id, n);
            f.Native.Call(storage, "Add", amount);
            return amount;
        }

        var log = Add("Log", 2);
        var plank = Add("Plank", 2);
        var saved = f.CaptureRaw(f.Discover())[1];
        bool Matches() => f.SameStock(saved, f.Native.Inventory);
        Assert.True(Matches());
        var extra = Add("Log", 1);
        Assert.False(Matches());
        f.Native.Call(storage, "Subtract", extra); // Registry now lists Plank before Log.
        Assert.True(Matches());

        // Deliberately malformed native rows, including two equal entries
        // in place of a missing good. Comparing row counts alone misses it.
        var rows = (IList)NativeInventoryRoleFixture.GetField(storage, "_registry");
        Assert.Equal(plank, rows[0]);
        rows[0] = log;
        Assert.False(Matches());
        rows[0] = Amount("plank", 2);
        Assert.False(Matches());
        rows[0] = plank;
        rows.Add(Amount("Plank", 0));
        Assert.True(Matches());
        rows[2] = Amount(" ", 0);
        Assert.False(Matches());
        rows[2] = Amount("Water", -1);
        Assert.False(Matches());
        rows[2] = log;
        Assert.False(Matches());
        rows.Clear();
        Assert.False(Matches());
    }

    [Fact]
    public void CheckingMixedStockDoesNotAllocatePerInventory()
    {
        using var f = new Fixture();
        var storage = NativeInventoryRoleFixture.GetField(f.Native.Inventory, "_storage");
        foreach (string good in new[] { "Log", "Plank", "MetalBlock" })
            f.Native.Call(storage, "Add", Activator.CreateInstance(f.Native.Stock.Amount.GetType(), good, 2));
        var saved = f.CaptureRaw(f.Discover())[1];
        var matches = f.BindStockCheck(saved, f.Native.Inventory);
        Assert.True(matches());

        // The day 452 colony had 218 mixed inventories on block objects.
        // Keep reflection, setup and assertions out of the measured loop.
        long start = GC.GetAllocatedBytesForCurrentThread();
        int accepted = 0;
        for (int i = 0; i < 218; i++)
            if (matches()) accepted++;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.Equal(218, accepted);
        Assert.True(allocated < 4096, $"Allocated {allocated} bytes checking mixed stock.");
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly NativeInventoryRoleFixture Native = new(input: true);
        internal readonly object Output, FactoryRole, OutputRole;
        private readonly Type _roles, _claim, _enum, _provider;
        internal Fixture()
        {
            var mod = Native.Stock.Resources.GetType().Assembly;
            _roles = mod.GetType("Wildfire.Timberborn.Runtime.TimberbornNativeInventoryRoles")!;
            _claim = _roles.GetNestedType("Claim", BindingFlags.NonPublic)!;
            _enum = mod.GetType("Wildfire.Timberborn.Mapping.TimberbornNativeInventoryRole")!;
            _provider = mod.GetType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider")!;
            NativeInventoryRoleFixture.Set(Native.Inventory, "<ComponentName>k__BackingField", "Native.Factory");
            FactoryRole = Native.Role("Manufactory");
            Output = RuntimeHelpers.GetUninitializedObject(Native.Inventory.GetType());
            foreach (var field in new[] { "_storage", "_reservedStock", "_reservedCapacity" })
                NativeInventoryRoleFixture.Set(Output, field, Activator.CreateInstance(Native.T("Timberborn.Goods", "GoodRegistry")));
            foreach (var field in new[] { "_allowedGoods", "_goodDisallower" })
                NativeInventoryRoleFixture.Set(Output, field, NativeInventoryRoleFixture.GetField(Native.Inventory, field));
            NativeInventoryRoleFixture.Set(Output, "<ComponentName>k__BackingField", "Native.Output");
            NativeInventoryRoleFixture.Set(Output, "<Capacity>k__BackingField", 10);
            Output.GetType().BaseType!.GetField("<Enabled>k__BackingField", NativeInventoryRoleFixture.Flags)!.SetValue(Output, true);
            OutputRole = RuntimeHelpers.GetUninitializedObject(Native.T("Timberborn.SimpleOutputBuildings", "SimpleOutputInventory"));
            Native.Call(OutputRole, "InitializeInventory", Output);
        }
        internal object Discover(bool omitOutput = false)
        {
            var inventories = Array.CreateInstance(Native.Inventory.GetType(), omitOutput ? 1 : 2);
            inventories.SetValue(Native.Inventory, 0); if (!omitOutput) inventories.SetValue(Output, 1);
            var claims = Array.CreateInstance(_claim, 2);
            claims.SetValue(Activator.CreateInstance(_claim, Enum.Parse(_enum, "Manufactory"), Native.Property(FactoryRole, "Inventory")), 0);
            claims.SetValue(Activator.CreateInstance(_claim, Enum.Parse(_enum, "SimpleOutput"), Native.Property(OutputRole, "Inventory")), 1);
            return _roles.GetMethod("ValidateClaims", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [inventories, claims])!;
        }
        internal object[] CaptureRaw(object bindings) => ((IEnumerable)_provider.GetMethod("CaptureInventories",
            BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [bindings])!).Cast<object>().ToArray();
        private MethodInfo StockCheck => _provider.GetMethod("SameInventoryStockReading", BindingFlags.Static | BindingFlags.NonPublic)!;
        internal bool SameStock(object saved, object inventory) => (bool)StockCheck.Invoke(null, [saved, inventory])!;
        internal Func<bool> BindStockCheck(object saved, object inventory) => Expression.Lambda<Func<bool>>(
            Expression.Call(StockCheck, Expression.Constant(saved), Expression.Constant(inventory))).Compile();
        internal TimberbornInventoryMaterial[] Capture(object bindings) => CaptureRaw(bindings).Select(value =>
        {
            var declaration = Native.Property(value, "Declaration")!;
            return new TimberbornInventoryMaterial(new((TimberbornNativeInventoryRole)Convert.ToInt32(Native.Property(declaration, "Role")),
                (string)Native.Property(declaration, "ComponentName")!), (bool)Native.Property(value, "Enabled")!,
                ((IEnumerable)Native.Property(value, "Stock")!).Cast<object>().Select(good => new TimberbornStoredGoodStack(
                    (string)Native.Property(good, "ResourceId")!, (int)Native.Property(good, "Amount")!)));
        }).ToArray();
        internal bool MatchesComponents(object expected)
        {
            var components = Array.CreateInstance(Native.Inventory.GetType(), 2);
            components.SetValue(Native.Inventory, 0);
            components.SetValue(Output, 1);
            return (bool)_roles.GetMethod("MatchesInventoryComponents", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [components, expected])!;
        }
        public void Dispose() => Native.Dispose();
    }
}
