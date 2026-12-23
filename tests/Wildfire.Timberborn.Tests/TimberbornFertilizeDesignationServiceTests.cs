using Wildfire.Timberborn.Fertilizer;

namespace Wildfire.Timberborn.Tests;

public sealed class TimberbornFertilizeDesignationServiceTests
{
    [Fact]
    public void BlockedFeedbackSurvivesAReleasedClaimUntilAnotherTripStarts()
    {
        var orders = new FertilizerOrders();
        orders.Add(10);
        Assert.Equal(FertilizerProgress.Pending, orders.Progress(10));
        using (var first = orders.TryClaim(10)!) first.Report(FertilizerProgress.Blocked);
        Assert.Equal(FertilizerProgress.Blocked, orders.Progress(10));
        using (var retry = orders.TryClaim(10)!)
        {
            retry.Report(FertilizerProgress.Detour);
            Assert.Equal(FertilizerProgress.Detour, orders.Progress(10));
        }
        Assert.Equal(FertilizerProgress.Pending, orders.Progress(10));
    }

    [Fact]
    public void RepaintingIsolatesDeliveryFeedbackFromCancelledTrip()
    {
        var orders = new FertilizerOrders();
        orders.Add(10);
        using var old = orders.TryClaim(10)!;
        orders.Remove(10);
        orders.Add(10);
        using var current = orders.TryClaim(10)!;
        current.Report(FertilizerProgress.Delivering);
        old.Report(FertilizerProgress.Blocked);
        old.Dispose();
        Assert.Equal(FertilizerProgress.Delivering, orders.Progress(10));
        current.Complete();
        Assert.Null(orders.Progress(10));
    }

    [Fact]
    public void LoadedDestinationObservesTheOriginalMarkWithoutClaimingIt()
    {
        var orders = new FertilizerOrders();
        var saved = new FertilizerOrders.SavedDestination(12);
        orders.Add(12);
        saved.Bind(orders);
        orders.Add(12, maintain: true);
        orders.Add(13);
        using var claim = orders.TryClaim(12);
        Assert.NotNull(claim);
        Assert.Equal(12, saved.Cell);
        orders.Remove(12);
        orders.Add(12, maintain: true);
        Assert.Equal(-1, saved.Cell);
        Assert.Null(orders.ResumeCell(saved.Cell));
        Assert.False(claim.IsCurrent);
    }

    [Fact]
    public void MissingMarkOnLoadCannotBeRecreatedForTheOldCarrier()
    {
        var orders = new FertilizerOrders();
        var saved = new FertilizerOrders.SavedDestination(12);
        saved.Bind(orders);
        orders.Add(12);
        Assert.Equal(-1, saved.Cell);
    }

    [Fact]
    public void OnlyOneUnambiguousOrderCanResumeAnOlderSave()
    {
        var orders = new FertilizerOrders();
        Assert.Null(orders.ResumeCell(null));
        orders.Add(12);
        Assert.Equal(12, orders.ResumeCell(null));
        orders.Add(10);
        Assert.Null(orders.ResumeCell(null));
        Assert.Equal(12, orders.ResumeCell(12));
        orders.Remove(12);
        Assert.Null(orders.ResumeCell(12));
        Assert.Null(orders.ResumeCell(-1));
    }

    [Fact]
    public void RepeatedPaintingCreatesOneOrderAndOnlyOneWorkerCanClaimIt()
    {
        var orders = new FertilizerOrders();
        orders.Add(10); orders.Add(10);
        using var first = orders.TryClaim(10);
        Assert.NotNull(first);
        Assert.True(first.IsCurrent);
        Assert.Null(orders.TryClaim(10));
        Assert.Equal(new[] { 10 }, orders.Cells);
    }

    [Fact]
    public void InterruptedTripLeavesPendingOrderAvailableWithoutCompletingIt()
    {
        var orders = new FertilizerOrders(); orders.Add(10);
        var trip = orders.TryClaim(10)!;
        trip.Dispose(); trip.Dispose();
        Assert.False(trip.IsCurrent);
        Assert.True(orders.Contains(10));
        using var replacement = orders.TryClaim(10);
        Assert.NotNull(replacement);
        Assert.True(replacement.IsCurrent);
    }

    [Fact]
    public void AcceptedApplicationCompletesExactlyOnceAndDoesNotRepeatWithoutNewPainting()
    {
        var orders = new FertilizerOrders(); orders.Add(10);
        using var trip = orders.TryClaim(10)!;
        trip.Complete();
        Assert.False(trip.IsCurrent);
        Assert.Empty(orders.Cells);
        Assert.Null(orders.TryClaim(10));
        Assert.Throws<InvalidOperationException>(trip.Complete);
        orders.Add(10);
        using var next = orders.TryClaim(10);
        Assert.NotNull(next);
    }

    [Fact]
    public void CancelAndRepaintCannotLetOldReceiptCompleteOrReleaseNewWorkersOrder()
    {
        var orders = new FertilizerOrders(); orders.Add(10);
        using var old = orders.TryClaim(10)!;
        orders.Remove(10); orders.Add(10);
        using var current = orders.TryClaim(10)!;
        Assert.False(old.IsCurrent);
        Assert.Throws<InvalidOperationException>(old.Complete);
        old.Dispose();
        Assert.True(current.IsCurrent);
        Assert.Null(orders.TryClaim(10));
        current.Complete();
        Assert.Empty(orders.Cells);
    }

    [Fact]
    public void SavedPendingCellsRestoreAsUnclaimedOrdersIncludingInterruptedTrips()
    {
        var orders = new FertilizerOrders(); orders.Add(12); orders.Add(10);
        using var trip = orders.TryClaim(10)!;
        var restored = new FertilizerOrders();
        foreach (int cell in orders.Cells) restored.Add(cell);
        Assert.Equal(new[] { 10, 12 }, restored.Cells);
        using var retry = restored.TryClaim(10);
        Assert.NotNull(retry);
        Assert.True(trip.IsCurrent);
    }

    [Fact]
    public void UnmarkedAndInvalidCellsCannotAcquireWork()
    {
        var orders = new FertilizerOrders();
        Assert.Null(orders.TryClaim(10));
        Assert.Throws<ArgumentOutOfRangeException>(() => orders.Add(-1));
    }
}
