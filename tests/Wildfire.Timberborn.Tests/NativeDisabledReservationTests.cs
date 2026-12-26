using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeDisabledReservationTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DisabledNativeInventoryReleasesReservationsAndGuardsPostMutationFailure(bool stock, bool failAfterDecrement)
    {
        using var fixture = new NativeReservationFixture(stock ? "Water" : "FertileAsh");
        fixture.Reserve(capacity: !stock);
        fixture.Disable();
        if (failAfterDecrement) fixture.OnInventoryChanged(() => throw new InvalidOperationException("release subscriber"));
        Action release = () => fixture.Call(fixture.Inventory, stock ? "UnreserveStock" : "UnreserveCapacity", fixture.Amount);
        if (failAfterDecrement)
        {
            Assert.Throws<TargetInvocationException>(() => fixture.Transfer(release));
            Assert.Equal(true, fixture.Get(fixture.Resources, "IsIndeterminate"));
            Assert.Throws<TargetInvocationException>(() => fixture.Transfer(release));
        }
        else { fixture.Transfer(release); fixture.Call(fixture.Resources, "ThrowIfSaveUnsafe"); }
        Assert.Equal(0, fixture.Reserved(stock));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BellWorkerStaysBusyUntilTheOriginalJobReleasesItsDisabledInventory(bool capacity)
    {
        var walk = new TimberbornFireWalkTests.Fixture();
        using var fixture = new NativeReservationFixture(capacity ? "FertileAsh" : "Water", walk.Native);
        var volunteer = fixture.Volunteer();
        Assert.Equal(false, fixture.Get(volunteer, "HasReservations"));

        fixture.Reserve(capacity);
        fixture.Disable();
        Assert.Equal(true, fixture.Get(volunteer, "HasReservations"));

        if (capacity)
            fixture.Transfer(() => fixture.Call(fixture.CreateAshCargo(), "ReleaseReservation"));
        else
            fixture.DeleteWarden(walk, ownedStation: true);
        Assert.Equal(false, fixture.Get(volunteer, "HasReservations"));
        fixture.Call(fixture.Resources, "ThrowIfSaveUnsafe");
    }

    [Fact]
    public void AshClearsRawStaleReferenceWithoutReenteringGuard()
    {
        using var fixture = new NativeReservationFixture("FertileAsh");
        fixture.Reserve(capacity: true);
        fixture.Disable();
        var cargo = fixture.CreateAshCargo();
        Assert.Equal(true, fixture.Get(cargo, "HasAnyReservation"));
        fixture.Transfer(() => fixture.Call(cargo, "ReleaseReservation"));
        Assert.Null(fixture.ReservedInventory(capacity: true));
        fixture.Call(fixture.Resources, "ThrowIfSaveUnsafe");
        // The fixture has no live GameObject: this exercises native stale-reference cleanup.
        // Disabled LIVE inventory decrement is covered directly above plus inspected Unreserve IL.
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AshRejectsDisabledForeignReservations(bool capacity)
    {
        using var fixture = new NativeReservationFixture("Water");
        fixture.Reserve(capacity);
        fixture.Disable();
        var cargo = fixture.CreateAshCargo();
        Assert.Equal(true, fixture.Get(cargo, "HasAnyReservation"));
        AssertReservationRejected(fixture, cargo);
    }

    [Theory]
    [InlineData("FertileAsh", 0, 5)]
    [InlineData("ContaminatedAsh", 5, 0)]
    public void PickupOnlyAcceptsCapacityForItsOwnGrade(string good, int expected, int other)
    {
        using var fixture = new NativeReservationFixture(good);
        fixture.Reserve(capacity: true);
        // This fixture has no live Unity object. Validate ownership on the raw reservation.
        fixture.Call(fixture.CreateAshCargo(expected), "Validate");
        AssertReservationRejected(fixture, fixture.CreateAshCargo(other));
        Assert.Same(fixture.Inventory, fixture.ReservedInventory(capacity: true));
    }

    [Theory]
    [InlineData("Water", 1, 0)]
    [InlineData("FertileAsh", 2, 0)]
    [InlineData("FertileAsh", 1, 7)]
    [InlineData("ContaminatedAsh", 1, 0)]
    public void AshCancellationPreservesAnotherLoad(string good, int units, int contamination)
    {
        using var fixture = new NativeReservationFixture(good, units: units);
        fixture.Reserve(capacity: true);
        fixture.Disable();
        var cargo = fixture.CreateAshCargo(contamination);
        AssertReservationRejected(fixture, cargo);

        fixture.Transfer(() => fixture.Call(cargo, "ReleaseReservation"));

        Assert.Same(fixture.Inventory, fixture.ReservedInventory(capacity: true));
        fixture.Call(fixture.Resources, "ThrowIfSaveUnsafe");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void AshCancellationPreservesVariableOrConsumingClaims(bool fixedAmount, bool consume)
    {
        using var fixture = new NativeReservationFixture("ContaminatedAsh");
        fixture.Reserve(capacity: true);
        // Native ReserveCapacity always books a fixed transfer. The loader reads both flags.
        var type = fixture.Get(fixture.Reserver, "CapacityReservation")!.GetType();
        var slot = Activator.CreateInstance(type, fixture.Inventory, fixture.Amount, fixedAmount, consume);
        NativeInjuryFixture.SetField(fixture.Reserver, "<CapacityReservation>k__BackingField", slot);
        var cargo = fixture.CreateAshCargo(7);
        AssertReservationRejected(fixture, cargo);

        fixture.Transfer(() => fixture.Call(cargo, "ReleaseReservation"));

        Assert.Equal(slot, fixture.Get(fixture.Reserver, "CapacityReservation"));
        fixture.Call(fixture.Resources, "ThrowIfSaveUnsafe");
    }

    private static void AssertReservationRejected(NativeReservationFixture fixture, object cargo)
    {
        var error = Assert.Throws<TargetInvocationException>(() => fixture.Call(cargo, "Validate"));
        Assert.IsType<InvalidOperationException>(error.InnerException);
    }

    [Fact]
    public void NativeReservationCallbackCanDisableTargetWithoutThrowingBeforeOwnerIsRecorded()
    {
        using var fixture = new NativeReservationFixture("FertileAsh");
        int calls = 0;
        fixture.OnInventoryChanged(() =>
        {
            calls++;
            Assert.Null(fixture.ReservedInventory(capacity: true));
            fixture.Disable();
        });
        fixture.Transfer(() => fixture.Call(fixture.Reserver, "ReserveCapacity", fixture.Inventory, fixture.Amount));
        Assert.Equal(1, calls);
        Assert.Equal(false, fixture.Get(fixture.Inventory, "Enabled"));
        Assert.Same(fixture.Inventory, fixture.ReservedInventory(capacity: true));
        Assert.Equal(1, fixture.Reserved(stock: false));
        fixture.Call(fixture.Resources, "ThrowIfSaveUnsafe");
        // Native callback reachability is proven here. Full Ash.TryReserve eligibility includes
        // Unity object liveness; its paired phase/cleanup branch still needs controller validation.
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WardenClearsOwnedRawStaleStockButDoesNotRetryPoisonedWrites(bool poisoned)
    {
        var walk = new TimberbornFireWalkTests.Fixture();
        using var fixture = new NativeReservationFixture("Water", walk.Native);
        fixture.Reserve(capacity: false);
        fixture.Disable();
        Assert.True(fixture.ExactRefill()); // Raw claim still matches, even though the inventory is disabled.
        if (poisoned) Assert.Throws<TargetInvocationException>(() => fixture.Transfer(() => throw new InvalidOperationException("prior fault")));
        fixture.DeleteWarden(walk, ownedStation: true);
        Assert.Equal(poisoned, fixture.ReservedInventory(capacity: false) is not null);
        Assert.Equal(poisoned, fixture.Get(fixture.Resources, "IsIndeterminate"));
    }

    [Fact]
    public void WardenDoesNotReleaseForeignDisabledStock()
    {
        var walk = new TimberbornFireWalkTests.Fixture();
        using var fixture = new NativeReservationFixture("Water", walk.Native);
        fixture.Reserve(capacity: false);
        fixture.Disable();
        fixture.DeleteWarden(walk, ownedStation: false);
        Assert.Same(fixture.Inventory, fixture.ReservedInventory(capacity: false));
        Assert.Equal(1, fixture.Reserved(stock: true));
        fixture.Call(fixture.Resources, "ThrowIfSaveUnsafe");
    }

    [Theory]
    [InlineData(WardenPhase.Idle, "Water", 1, "ReserveExactStockAmount")]
    [InlineData(WardenPhase.Returning, "Water", 1, "ReserveExactStockAmount")]
    [InlineData(WardenPhase.Fetching, "WildfireFoam", 1, "ReserveExactStockAmount")]
    [InlineData(WardenPhase.Fetching, "Water", 2, "ReserveExactStockAmount")]
    [InlineData(WardenPhase.Fetching, "Water", 1, "ReserveNotLessThanStockAmount")]
    [InlineData(WardenPhase.Fetching, "Water", 1, "ReserveNotLessThanStockAmountConsuming")]
    public void WardenDeletionPreservesOtherClaimsAtTheSameStation(
        WardenPhase phase, string good, int units, string reserve)
    {
        var walk = new TimberbornFireWalkTests.Fixture();
        using var fixture = new NativeReservationFixture(good, walk.Native, units);
        fixture.Call(fixture.Inventory, "GiveExisting", fixture.Amount);
        fixture.Call(fixture.Reserver, reserve, fixture.Inventory, fixture.Amount);
        var before = fixture.Get(fixture.Reserver, "StockReservation");
        fixture.Disable();

        fixture.DeleteWarden(walk, ownedStation: true, phase);

        Assert.Same(fixture.Inventory, fixture.ReservedInventory(capacity: false));
        Assert.Equal(before, fixture.Get(fixture.Reserver, "StockReservation"));
        Assert.Equal(1, walk.Unsubscriptions);
        fixture.Call(fixture.Resources, "ThrowIfSaveUnsafe");
    }

    [Fact]
    public void CapacityBookedByAStockCallbackBlocksPickupButOnlyTheRefillClaimIsReleased()
    {
        var walk = new TimberbornFireWalkTests.Fixture();
        using var station = new NativeReservationFixture("Water", walk.Native);
        using var store = new NativeReservationFixture("Water", walk.Native);
        station.Call(station.Inventory, "GiveExisting", station.Amount);
        station.OnInventoryChanged(() => station.Call(station.Reserver, "ReserveCapacity", store.Inventory, store.Amount));
        station.Call(station.Reserver, "ReserveExactStockAmount", station.Inventory, station.Amount);

        Assert.False(station.ExactRefill());
        Assert.Same(station.Inventory, station.ReservedInventory(capacity: false));
        Assert.Same(store.Inventory, station.ReservedInventory(capacity: true));
        station.DeleteWarden(walk, ownedStation: true);
        Assert.Null(station.ReservedInventory(capacity: false));
        Assert.Same(store.Inventory, station.ReservedInventory(capacity: true));
        Assert.Equal(1, store.Reserved(stock: false));
        station.Call(station.Resources, "ThrowIfSaveUnsafe");
    }

    [Fact]
    public void NativeReserveCallbackFailurePoisonsBeforeReservationOwnerIsRecorded()
    {
        using var fixture = new NativeReservationFixture("Water");
        fixture.Call(fixture.Inventory, "GiveExisting", fixture.Amount);
        fixture.OnInventoryChanged(() => throw new InvalidOperationException("reserve subscriber"));
        bool phaseCommitted = false;
        Assert.Throws<TargetInvocationException>(() => fixture.Transfer(() =>
        {
            fixture.Call(fixture.Reserver, "ReserveExactStockAmount", fixture.Inventory, fixture.Amount);
            phaseCommitted = true;
        }));
        Assert.False(phaseCommitted);
        Assert.Equal(1, fixture.Reserved(stock: true));
        Assert.Null(fixture.ReservedInventory(capacity: false));
        Assert.Equal(true, fixture.Get(fixture.Resources, "IsIndeterminate"));
        Assert.Throws<TargetInvocationException>(() => fixture.Call(fixture.Resources, "ThrowIfSaveUnsafe"));
    }
}

/// <summary>Installed native inventory/reserver methods, no Unity entity, navigation or live world.</summary>
internal sealed class NativeReservationFixture : IDisposable
{
    private readonly NativeManagedTestContext _native;
    private readonly Assembly _mod;
    private readonly Type _baseType;
    internal object Inventory { get; }
    internal object Reserver { get; }
    internal object Resources { get; }
    internal object Amount { get; }
    internal NativeReservationFixture(string goodId, NativeManagedTestContext? native = null, int units = 1)
    {
        _native = native ?? new();
        _mod = _native.LoadMod();
        var inventories = _native.LoadNative("Timberborn.InventorySystem");
        var goods = _native.LoadNative("Timberborn.Goods");
        var components = _native.LoadNative("Timberborn.BaseComponentSystem");
        _baseType = components.GetType("Timberborn.BaseComponentSystem.BaseComponent")!;
        Inventory = Make(inventories.GetType("Timberborn.InventorySystem.Inventory")!);
        Reserver = Make(inventories.GetType("Timberborn.InventorySystem.GoodReserver")!);
        foreach (var field in new[] { "_storage", "_reservedStock", "_reservedCapacity" })
            Set(Inventory, field, Activator.CreateInstance(goods.GetType("Timberborn.Goods.GoodRegistry")!));
        Set(Inventory, "<Capacity>k__BackingField", units);
        Set(Inventory, "_goodDisallower", Activator.CreateInstance(inventories.GetType("Timberborn.InventorySystem.NullGoodDisallower")!));
        var allowed = Activator.CreateInstance(goods.GetType("Timberborn.Goods.StorableGoodRegistry")!)!;
        var storable = goods.GetType("Timberborn.Goods.StorableGood")!.GetMethod("CreateAsTakeable")!.Invoke(null, new[] { goodId });
        var storableAmount = goods.GetType("Timberborn.Goods.StorableGoodAmount")!;
        var allowedArray = Array.CreateInstance(storableAmount, 1);
        allowedArray.SetValue(Activator.CreateInstance(storableAmount, storable, units), 0);
        Call(allowed, "Add", allowedArray);
        Set(Inventory, "_allowedGoods", allowed);
        _baseType.GetField("<Enabled>k__BackingField", Flags)!.SetValue(Inventory, true);
        // A null cached GameObject models the native stale/deleted-reference branch. We do not
        // fake Unity liveness or instantiate an engine object. Live decrement is tested on Inventory.
        var cache = Make(components.GetType("Timberborn.BaseComponentSystem.ComponentCache")!);
        _baseType.GetField("_componentCache", Flags)!.SetValue(Inventory, cache);
        Amount = Activator.CreateInstance(goods.GetType("Timberborn.Goods.GoodAmount")!, goodId, units)!;
        Resources = Activator.CreateInstance(_mod.GetType("Wildfire.Timberborn.Resources.NativeResourceCoordinator")!)!;
    }

    internal object SingleGoodFilter(string good)
    {
        var filter = Make(Inventory.GetType().Assembly.GetType("Timberborn.InventorySystem.SingleGoodAllower")!);
        Call(filter, "Initialize", Inventory);
        Call(filter, "Allow", good);
        Set(Inventory, "_goodDisallower", filter);
        return filter;
    }
    internal object CreateAshCargo(int contamination = 0) => CreateAshCargo(out _, out _, contamination);
    internal object CreateAshCargo(out object carrier, out object cycle, int contamination)
    {
        var carrying = _native.LoadNative("Timberborn.Carrying");
        carrier = Make(carrying.GetType("Timberborn.Carrying.GoodCarrier")!);
        cycle = Activator.CreateInstance(_mod.GetType("Wildfire.Timberborn.Ash.AshHarvestCycle")!)!;
        Call(cycle, "SelectDeposit", 0, contamination);
        return Activator.CreateInstance(_mod.GetType("Wildfire.Timberborn.Ash.AshHarvestCargo")!, Flags, null,
            new[] { carrier, Reserver, Resources, cycle }, null)!;
    }
    internal void Reserve(bool capacity)
    {
        if (!capacity) Call(Inventory, "GiveExisting", Amount);
        Call(Reserver, capacity ? "ReserveCapacity" : "ReserveExactStockAmount", Inventory, Amount);
    }
    internal object? Reserved(bool stock) => Call(Inventory.GetType().GetField(stock ? "_reservedStock" : "_reservedCapacity", Flags)!.GetValue(Inventory)!, "Amount", Get(Amount, "GoodId"));
    internal object? ReservedInventory(bool capacity) => Get(Get(Reserver, capacity ? "CapacityReservation" : "StockReservation")!, "Inventory");
    internal void Disable() => _baseType.GetField("<Enabled>k__BackingField", Flags)!.SetValue(Inventory, false);
    internal void Transfer(Action action) => Call(Resources, "TransferInventory", action);
    internal object Volunteer()
    {
        var volunteer = Make(_mod.GetType("Wildfire.Timberborn.FireBell.BorrowedDutyExecutor")!);
        Set(volunteer, "_reserver", Reserver);
        return volunteer;
    }
    internal bool ExactRefill() => (bool)_mod.GetType("Wildfire.Timberborn.FireResponse.WardenEquipment")!
        .GetMethod("ExactRefill", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [Inventory, Reserver])!;
    internal void DeleteWarden(TimberbornFireWalkTests.Fixture walk, bool ownedStation, WardenPhase phase = WardenPhase.Fetching)
    {
        var station = Make(_mod.GetType("Wildfire.Timberborn.FireResponse.WardenStation")!);
        Call(station, "InitializeInventory", ownedStation ? Inventory : Make(Inventory.GetType()));
        var type = _mod.GetType("Wildfire.Timberborn.FireResponse.WardenExecutor")!;
        var warden = Activator.CreateInstance(type, null, null, Resources, null, null)!;
        var sortie = type.GetField("_sortie", Flags)!.GetValue(warden)!;
        Call(sortie, "Restore", (int)phase, .1f);
        Set(warden, "_station", station);
        Set(warden, "_reserver", Reserver);
        Set(warden, "_movement", walk.Helper);
        Call(warden, "DeleteEntity");
    }
    internal void OnInventoryChanged(Action action)
    {
        var eventInfo = Inventory.GetType().GetEvent("InventoryChanged")!;
        var parameters = eventInfo.EventHandlerType!.GetMethod("Invoke")!.GetParameters().Select(p => Expression.Parameter(p.ParameterType));
        var handler = Expression.Lambda(eventInfo.EventHandlerType,
            Expression.Call(Expression.Constant(action), typeof(Action).GetMethod("Invoke")!), parameters).Compile();
        eventInfo.AddEventHandler(Inventory, handler);
    }
    internal object? Call(object owner, string name, params object?[] args) => owner.GetType().GetMethods(Flags)
        .Single(m => m.Name == name && m.GetParameters().Length == args.Length && m.GetParameters()
            .Select((p, i) => args[i] is null || p.ParameterType.IsInstanceOfType(args[i])).All(value => value)).Invoke(owner, args);
    internal object? Get(object owner, string name) => owner.GetType().GetProperty(name, Flags)!.GetValue(owner);
    private static object Make(Type type) => RuntimeHelpers.GetUninitializedObject(type);
    private static void Set(object owner, string name, object? value) => owner.GetType().GetField(name, Flags)!.SetValue(owner, value);
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    public void Dispose() => _native.Dispose();
}
