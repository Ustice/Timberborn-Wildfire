using Wildfire.Core;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Core.Tests;

public sealed class BurnOrdersTests
{
    private static readonly FireSimWind East = new(1, 0, .6f);
    private readonly BurnSite _pine = new(Guid.NewGuid(), 41);
    private readonly BurnSite _oak = new(Guid.NewGuid(), 13);

    [Fact]
    public void WindDescriptionPointsWhereSmokeTravelsInTheCurrentView()
    {
        Assert.Equal("Wildfire.Burn.Wind", BurnWind.Project(0, 0, .5f).DirectionKey);
        Assert.Equal("Wildfire.Burn.NoWind", BurnWind.Project(1, 0, 0).DirectionKey);
        Assert.Equal(new BurnWind(1, 41), BurnWind.Project(1, 1, .4137f));
        Assert.Equal(new BurnWind(-2, 1), BurnWind.Project(0, -1, .003f));
        // A tilted camera foreshortens the vertical component.
        foreach (var (x, y, label, opposite) in new[]
        {
            (1f, .2f, "Right", "Left"), (1f, .6f, "UpperRight", "LowerLeft"),
            (-.1f, .5f, "Up", "Down"), (-1f, .6f, "UpperLeft", "LowerRight")
        })
        {
            Assert.Equal("Wildfire.Burn.Wind" + label, BurnWind.Project(x, y, 1).DirectionKey);
            Assert.Equal("Wildfire.Burn.Wind" + opposite, BurnWind.Project(-x, -y, 1).DirectionKey);
        }
    }

    [Fact]
    public void ConfirmTwiceSaveReloadAndDispatchOnlyOnce()
    {
        var orders = new BurnOrders();
        orders.Add([_pine, _oak], East);
        orders.Add([_pine], East);
        var restored = new BurnOrders();
        Assert.True(restored.Restore(orders.Encode()));
        for (int step = 1; step <= 5; step++)
        {
            var pending = restored.Prepare([_pine, _oak], East);
            Assert.Equal(new[] { 13, 41 }, pending.Smoke.Select(c => c.Cell));
            Assert.Empty(pending.Sparks);
            Assert.All(pending.Smoke, cue => Assert.Equal(5 - step, cue.Remaining));
            Assert.Empty(restored.Complete());
            string save = restored.Encode();
            restored = new BurnOrders();
            Assert.True(restored.Restore(save));
        }
        var ignition = restored.Prepare([_pine, _oak], East);
        Assert.Empty(ignition.Smoke);
        Assert.Equal(new[] { 13, 41 }, ignition.Sparks);
        Assert.Equal(ignition.Sparks, restored.Complete());
        Assert.Empty(restored.Prepare([_pine, _oak], East).Sparks);
        Assert.Equal("", restored.Encode());
    }

    [Fact]
    public void NewSelectionDoesNotRestartOrSkipAnotherSitesLeadIn()
    {
        var orders = new BurnOrders();
        orders.Add([_pine], East);
        for (int step = 1; step <= 5; step++)
        {
            if (step == 2) orders.Add([_pine, _oak], East);
            var pending = orders.Prepare([_pine, _oak], East);
            Assert.Empty(pending.Sparks);
            Assert.Equal(step == 1 ? new[] { 41 } : new[] { 13, 41 }, pending.Smoke.Select(c => c.Cell));
            orders.Complete();
        }
        var mixed = orders.Prepare([_pine, _oak], East);
        Assert.Equal(41, Assert.Single(mixed.Sparks));
        Assert.Equal(13, Assert.Single(mixed.Smoke).Cell);
        orders.Complete();
        Assert.Equal(13, Assert.Single(orders.Prepare([_oak], East).Sparks));
    }

    [Fact]
    public void RetryCannotAdvanceTheCountdownOrDuplicateAChange()
    {
        var orders = new BurnOrders();
        orders.Add([_pine], East);
        for (int step = 1; step <= 5; step++)
        {
            Assert.Equal(41, Assert.Single(orders.Prepare([_pine], East).Smoke).Cell);
            var retry = orders.Prepare([_pine], East);
            Assert.Empty(retry.Smoke);
            Assert.Empty(retry.Sparks);
            Assert.Empty(orders.Complete());
        }
        Assert.Equal(41, Assert.Single(orders.Prepare([_pine], East).Sparks));
    }

    [Fact]
    public void ExistingOrdersKeepTheirPromisedIgnitionTime()
    {
        var orders = new BurnOrders();
        Assert.True(orders.Restore($"{_pine.Owner:N}/41/1/0/0.6/smoke,{_oak.Owner:N}/13/1/0/0.6"));
        var first = orders.Prepare([_pine, _oak], East);
        Assert.Equal(13, Assert.Single(first.Sparks));
        Assert.Equal(41, Assert.Single(first.Smoke).Cell);
        orders.Complete();
        Assert.Equal(41, Assert.Single(orders.Prepare([_pine], East).Sparks));
    }

    [Fact]
    public void SmokeDoesNotCommitAnUnsafeSpark()
    {
        var orders = new BurnOrders();
        orders.Add([_pine, _oak], East);
        orders.Prepare([_pine, _oak], East);
        orders.Complete();
        var result = orders.Prepare([_pine, new(Guid.NewGuid(), 13)], FireSimWind.None);
        Assert.Empty(result.Sparks);
        Assert.Equal(1, result.WindCancelled);
        Assert.Empty(orders.Owners);
    }

    [Fact]
    public void ReplacedMovedAndNowWetTargetsExpire()
    {
        var orders = new BurnOrders();
        orders.Add([_pine, _oak, new(Guid.NewGuid(), 47)], East);
        Assert.Empty(orders.Prepare([new(Guid.NewGuid(), _pine.Cell), _oak with { Cell = 14 }], East).Smoke);
        orders.Complete();
        Assert.Empty(orders.Prepare([_pine, _oak], East).Smoke);
    }

    [Theory]
    [InlineData(0, -1, 0, .6f)]
    [InlineData(0, 0, 1, .6f)]
    [InlineData(0, 1, 0, .61f)]
    [InlineData(0, 0, 0, 0)]
    [InlineData(2, 0, 1, .6f)]
    [InlineData(5, 0, 1, .6f)]
    public void ChangedWindAfterReloadCancelsWithoutAutomaticallyRetrying(
        int completed, float x, float y, float strength)
    {
        var orders = new BurnOrders();
        orders.Add([_pine, _oak], East);
        for (int step = 1; step <= completed; ++step)
        {
            Assert.Equal(2, orders.Prepare([_pine, _oak], East).Smoke.Length);
            orders.Complete();
        }

        var restored = new BurnOrders();
        Assert.True(restored.Restore(orders.Encode()));
        var (smoke, sparks, cancelled) = restored.Prepare([_pine, _oak], new(x, y, strength));
        Assert.Empty(smoke);
        Assert.Empty(sparks);
        Assert.Equal(2, cancelled);
        Assert.Empty(restored.Complete());
        Assert.Empty(restored.Encode());
        var originalWind = restored.Prepare([_pine, _oak], East);
        Assert.Empty(originalWind.Smoke);
        Assert.Empty(originalWind.Sparks);
    }

    [Fact]
    public void RevisedSelectionOnlyUpdatesItsOwnWindAndLegacyOrdersStillRequireTheSameOwner()
    {
        var orders = new BurnOrders();
        var older = new BurnSite(Guid.NewGuid(), 44);
        var replaced = new BurnSite(Guid.NewGuid(), 75);
        Assert.True(orders.Restore($"{older.Owner:N}/44,{replaced.Owner:N}/75"));
        orders.Add([_pine, _oak], East);
        var north = new FireSimWind(0, 1, .3f);
        orders.Add([_oak], north);
        var restored = new BurnOrders();
        Assert.True(restored.Restore(orders.Encode()));
        var (smoke, sparks, cancelled) = restored.Prepare([_oak, _pine, older, new(Guid.NewGuid(), 75)], north);
        Assert.Equal(13, Assert.Single(smoke).Cell);
        Assert.Equal(44, Assert.Single(sparks));
        Assert.Equal(1, cancelled);
    }

    [Fact]
    public void WindComparisonToleratesFloatRoundTripsAndDistinguishesCalm()
    {
        var orders = new BurnOrders();
        var wind = new FireSimWind(-.8f, .6f, .2110433f);
        orders.Add([_pine], wind);
        var restored = new BurnOrders();
        Assert.True(restored.Restore(orders.Encode()));
        var rounded = new FireSimWind(-.79999995f, .6f, .21104331f);
        Assert.Equal(41, Assert.Single(restored.Prepare([_pine], rounded).Smoke).Cell);
        orders.Add([_pine], FireSimWind.None);
        Assert.True(restored.Restore(orders.Encode()));
        Assert.Equal(1, restored.Prepare([_pine], East).WindCancelled);
        Assert.Equal(41, Assert.Single(orders.Prepare([_pine], default).Smoke).Cell);
    }

    [Theory]
    [InlineData("1/0/0.6/0")]
    [InlineData("1/0/0.6/6")]
    [InlineData("1/0/0.6/-1")]
    [InlineData("1/0/0.6/bad")]
    [InlineData("1/0/0.6/smoke/smoke")]
    [InlineData("0/0/1")]
    [InlineData("1/0/-1")]
    [InlineData("NaN/0/1")]
    [InlineData("1/0/Infinity")]
    [InlineData("1/0/0")]
    [InlineData("1/0")]
    [InlineData("0/2/.85")]
    public void InvalidWindRejectsEntireQueue(string wind)
    {
        var orders = new BurnOrders();
        Assert.False(orders.Restore($"{_pine.Owner:N}/41,{_oak.Owner:N}/13/{wind}"));
        Assert.Empty(orders.Prepare([_pine, _oak], East).Smoke);
    }

    [Fact]
    public void MalformedOrAmbiguousOrdersCannotIgniteEvenTheValidPrefix()
    {
        var orders = new BurnOrders();
        orders.Add([_pine], East);
        var encoded = orders.Encode();
        foreach (string suffix in new[] { "x", encoded, $"{Guid.Empty:N}/22", $"{_oak.Owner:N}/-1" })
        {
            Assert.False(orders.Restore(encoded + "," + suffix));
            Assert.Equal(0, orders.Count);
        }
    }
}
