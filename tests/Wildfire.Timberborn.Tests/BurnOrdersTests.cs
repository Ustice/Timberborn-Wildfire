using Wildfire.Core;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Core.Tests;

public sealed class BurnOrdersTests
{
    private readonly BurnSite _pine = new(Guid.NewGuid(), 41);
    private readonly BurnSite _oak = new(Guid.NewGuid(), 13);

    [Fact]
    public void ConfirmTwiceSaveReloadAndDispatchOnlyOnce()
    {
        var orders = new BurnOrders();
        orders.Add([_pine, _oak]);
        orders.Add([_pine]);
        var restored = new BurnOrders();
        Assert.True(restored.Restore(orders.Encode()));
        Assert.Equal(new[] { 13, 41 }, restored.TakeMatching([_pine, _oak]));
        Assert.Empty(restored.TakeMatching([_pine, _oak]));
        Assert.Equal("", restored.Encode());
    }

    [Fact]
    public void ReplacedMovedAndNowWetTargetsExpire()
    {
        var orders = new BurnOrders();
        orders.Add([_pine, _oak, new(Guid.NewGuid(), 47)]);
        Assert.Empty(orders.TakeMatching([new(Guid.NewGuid(), _pine.Cell), _oak with { Cell = 14 }]));
        Assert.Empty(orders.TakeMatching([_pine, _oak]));
    }

    [Fact]
    public void MalformedOrAmbiguousOrdersCannotIgniteEvenTheValidPrefix()
    {
        var orders = new BurnOrders();
        orders.Add([_pine]);
        var encoded = orders.Encode();
        foreach (string suffix in new[] { "x", encoded, $"{Guid.Empty:N}/22", $"{_oak.Owner:N}/-1" })
        {
            Assert.False(orders.Restore(encoded + "," + suffix));
            Assert.Equal(0, orders.Count);
        }
    }
}
