using System.Reflection;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

// Actual Inventory stock and accounting methods. Entity deletion/creation is verified in the game.
public sealed class NativeRebuildInventoryTests
{
    [Fact]
    public void RebuildPreservesSurvivingWorkshopStockIncludingReservedGoodsWithoutProductionCredit()
    {
        using var f = new Fixture();
        f.Source.Stock.Reserve(capacity: false);
        f.Source.Give();
        f.Source.Give();
        f.Source.ConsumeOne(); // The burn consumer ran before reconstruction: two survive, one reserved.
        var snapshot = f.Capture();
        f.Apply(snapshot);
        Assert.Equal(2, f.Amount(f.Destination));
        Assert.Equal(0, f.Source.Production);
        Assert.Equal(1, f.Source.Consumption);
    }

    [Fact]
    public void RebuildCannotOverwriteUnexpectedDestinationStock()
    {
        using var f = new Fixture();
        f.Source.Give();
        var snapshot = f.Capture();
        f.Source.Call(f.Destination, "GiveExistingIgnoringCapacity", f.Source.Stock.Amount);
        Assert.Throws<TargetInvocationException>(() => f.Apply(snapshot));
        Assert.Equal(1, f.Amount(f.Destination));
    }

    [Fact]
    public void RebuildCannotReplayAfterRestoredStockHasBeenConsumed()
    {
        using var f = new Fixture();
        f.Source.Give();
        var snapshot = f.Capture();
        f.Apply(snapshot);
        f.Source.Call(f.Destination, "TakeConsumed", f.Source.Stock.Amount);
        Assert.Equal(0, f.Amount(f.Destination));
        Assert.Throws<TargetInvocationException>(() => f.Apply(snapshot));
        Assert.Equal(0, f.Amount(f.Destination));
    }

    [Fact]
    public void NativeRestoreCallbackFailurePoisonsGuardAndCannotReplayTheStock()
    {
        using var f = new Fixture();
        f.Source.Give();
        var snapshot = f.Capture();
        var cause = new InvalidOperationException("native inventory subscriber failed");
        f.OnDestinationChanged(() => throw cause);
        var error = Assert.Throws<TargetInvocationException>(() => f.Source.Stock.Transfer(() => f.Apply(snapshot)));
        Assert.Same(cause, error.GetBaseException());
        Assert.Equal(1, f.Amount(f.Destination)); // Native storage mutated before notifying observers.
        Assert.Equal(true, f.Source.Stock.Get(f.Source.Stock.Resources, "IsIndeterminate"));
        Assert.Throws<TargetInvocationException>(() => f.Apply(snapshot));
        Assert.Equal(1, f.Amount(f.Destination));
    }

    [Fact]
    public void ConstructionStockIsNotCopiedAlongsideBodyMaterialRestoration()
    {
        using var f = new Fixture("ConstructionSite");
        f.Source.Give();
        f.Apply(f.Capture());
        Assert.Equal(0, f.Amount(f.Destination));
    }

    [Fact]
    public void AmbiguousSourceInventoryNamesRejectBeforeReconstruction()
    {
        using var f = new Fixture();
        f.Source.Give();
        var inventories = Array.CreateInstance(f.Source.Inventory.GetType(), 2);
        inventories.SetValue(f.Source.Inventory, 0); inventories.SetValue(f.Destination, 1);
        var helper = f.Source.Stock.Resources.GetType().Assembly.GetType(
            "Wildfire.Timberborn.Compatibility.TimberbornRebuildInventorySnapshot")!;
        Assert.Throws<TargetInvocationException>(() => helper.GetMethod("CaptureAll")!.Invoke(null, [inventories]));
        Assert.Equal(1, f.Amount(f.Source.Inventory));
        Assert.Equal(0, f.Amount(f.Destination));
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly NativeInventoryRoleFixture Source = new(input: true);
        internal readonly object Destination;
        private readonly Type _snapshot;
        internal Fixture(string name = "Manufactory")
        {
            NativeInventoryRoleFixture.Set(Source.Inventory, "<ComponentName>k__BackingField", name);
            Destination = RuntimeHelpers.GetUninitializedObject(Source.Inventory.GetType());
            foreach (var field in new[] { "_storage", "_reservedStock", "_reservedCapacity", "_allowedGoods" })
                NativeInventoryRoleFixture.Set(Destination, field,
                    Activator.CreateInstance(NativeInventoryRoleFixture.GetField(Source.Inventory, field).GetType()));
            NativeInventoryRoleFixture.Set(Destination, "_goodDisallower",
                NativeInventoryRoleFixture.GetField(Source.Inventory, "_goodDisallower"));
            NativeInventoryRoleFixture.Set(Destination, "<ComponentName>k__BackingField", name);
            Source.Call(Source.Balance, "OnInventoryRegistered", null, Destination);
            _snapshot = Source.Stock.Resources.GetType().Assembly.GetType(
                "Wildfire.Timberborn.Compatibility.TimberbornRebuildInventorySnapshot")!;
        }
        internal object Capture() => _snapshot.GetMethod("Capture")!.Invoke(null, [Source.Inventory])!;
        internal void Apply(object snapshot) => _snapshot.GetMethod("ApplyTo", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(snapshot, [Destination]);
        internal void OnDestinationChanged(Action action)
        {
            var evt = Destination.GetType().GetEvent("InventoryChanged")!;
            var args = evt.EventHandlerType!.GetMethod("Invoke")!.GetParameters()
                .Select(p => Expression.Parameter(p.ParameterType)).ToArray();
            evt.AddEventHandler(Destination, Expression.Lambda(evt.EventHandlerType,
                Expression.Invoke(Expression.Constant(action)), args).Compile());
        }
        internal int Amount(object inventory) => (int)Source.Call(inventory, "AmountInStock", "Log")!;
        public void Dispose() => Source.Dispose();
    }
}
