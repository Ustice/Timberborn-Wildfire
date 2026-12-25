using System.Reflection;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeSupplyReservationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StockCallbackKeepsItsOwnCapacityEvenForAnIdenticalLoad(bool samePost)
    {
        using var trip = new Trip();
        var source = trip.Source;
        using var other = new NativeReservationFixture("Water", trip.Native, units: 2);
        var post = samePost ? trip.Post : other;
        source.OnInventoryChanged(() => source.Call(source.Reserver, "ReserveCapacity", post.Inventory, post.Amount));

        Assert.False(trip.Book());

        Assert.Null(source.ReservedInventory(capacity: false));
        Assert.Same(post.Inventory, source.ReservedInventory(capacity: true));
        Assert.Equal(2, post.Reserved(stock: false));
        source.Call(source.Resources, "ThrowIfSaveUnsafe");
    }

    [Fact]
    public void StockCallbackCannotSaveTheHalfBookingAndCanCloseThePost()
    {
        using var trip = new Trip();
        var source = trip.Source;
        bool blocked = false;
        source.OnInventoryChanged(() =>
        {
            blocked = Record.Exception(() => source.Call(source.Resources, "ThrowIfSaveUnsafe"))?.GetBaseException()
                is InvalidOperationException;
            trip.Post.Disable();
        });

        Assert.False(trip.Book());

        Assert.True(blocked);
        Assert.Null(source.ReservedInventory(capacity: false));
        Assert.Null(source.ReservedInventory(capacity: true));
        source.Call(source.Resources, "ThrowIfSaveUnsafe");
    }

    [Fact]
    public void FailedStockNotificationLeavesAnUncertainWriteAndBlocksSaving()
    {
        using var trip = new Trip();
        var source = trip.Source;
        var failure = new InvalidOperationException("stock observer");
        source.OnInventoryChanged(() => throw failure);

        Assert.Same(failure, Assert.Throws<TargetInvocationException>(() => trip.Book()).GetBaseException());

        Assert.Equal(2, source.Reserved(stock: true));
        Assert.Null(source.ReservedInventory(capacity: false));
        Assert.Equal(0, trip.Post.Reserved(stock: false));
        Assert.Equal(true, source.Get(source.Resources, "IsIndeterminate"));
        Assert.Throws<TargetInvocationException>(() => source.Call(source.Resources, "ThrowIfSaveUnsafe"));
    }

    [Fact]
    public void DisabledCapacityFromAnotherJobStillBlocksTheNextOffer()
    {
        using var trip = new Trip();
        var source = trip.Source;
        using var other = new NativeReservationFixture("Water", trip.Native);
        source.Call(source.Reserver, "ReserveCapacity", other.Inventory, other.Amount);
        other.Disable();

        Assert.False(trip.Book());

        Assert.Same(other.Inventory, source.ReservedInventory(capacity: true));
        Assert.Equal(0, source.Reserved(stock: true));
        Assert.Equal(0, trip.Post.Reserved(stock: false));
    }

    [Fact]
    public void InvalidationDuringStockReservationStopsFurtherWrites()
    {
        using var trip = new Trip();
        var source = trip.Source;
        source.OnInventoryChanged(() => source.Call(source.Resources, "InvalidateAfterLifecycleFailure"));

        Assert.IsType<InvalidOperationException>(
            Assert.Throws<TargetInvocationException>(() => trip.Book()).GetBaseException());

        Assert.Same(source.Inventory, source.ReservedInventory(capacity: false));
        Assert.Null(source.ReservedInventory(capacity: true));
        Assert.Equal(0, trip.Post.Reserved(stock: false));
        Assert.Throws<TargetInvocationException>(() => source.Call(source.Resources, "ThrowIfSaveUnsafe"));
    }

    // A detached inventory exercises native callbacks and raw claims. The
    // paired live booking and physical release run in WardenWalkBench.
    private sealed class Trip : IDisposable
    {
        internal NativeManagedTestContext Native { get; } = new();
        internal NativeReservationFixture Source { get; }
        internal NativeReservationFixture Post { get; }
        private readonly object _routes;

        internal Trip()
        {
            Source = new("Water", Native, units: 2);
            Post = new("Water", Native, units: 2);
            Source.Call(Source.Inventory, "GiveExisting", Source.Amount);
            var routes = Native.LoadMod().GetType("Wildfire.Timberborn.FireResponse.SupplyRoutes")!;
            _routes = Activator.CreateInstance(routes, null, null, Source.Resources)!;
        }

        internal bool Book() => (bool)Source.Call(_routes, "TryBook", Source.Reserver, Source.Inventory, Post.Inventory, Source.Amount)!;
        public void Dispose() => Native.Dispose();
    }
}
