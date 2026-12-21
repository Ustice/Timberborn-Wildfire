using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class AirResponseOrderTests
{
    private sealed record Device(Guid Id, int Outlet, bool Active = true);
    private static readonly Device West = new(new Guid("00000000-0000-0000-0000-000000000001"), 1);
    private static readonly Device East = new(new Guid("00000000-0000-0000-0000-000000000002"), 3);

    [Fact]
    public void LateRemovalCannotUnregisterAReplacementWithTheSameSavedId()
    {
        var order = new AirResponseOrder<Device>();
        var replacement = West with { };
        order.Register(West.Id, West);
        order.Register(West.Id, replacement);
        order.Remove(West.Id, West);
        Assert.Equal(1, order.Count);
        Assert.Same(replacement, order.At(0));
    }

    [Theory]
    [InlineData(20u, 1)]
    [InlineData(21u, 3)]
    public void RegistrationOrderCannotFlipTheFanOutletOrChargeTheOtherTower(uint tick, int outlet)
    {
        var order = new AirResponseOrder<Device>();
        order.Register(West.Id, West);
        order.Register(East.Id, East);
        CheckOffers(order, tick, outlet);

        // A load or a repair can register the same buildings in reverse order.
        order.Remove(West.Id, West);
        CheckOffers(order, tick, East.Outlet);
        order.Register(West.Id, West);
        CheckOffers(order, tick, outlet);
    }

    [Fact]
    public void AnIdleBuildingDoesNotChangeWhichOutletGetsSmoke()
    {
        var order = new AirResponseOrder<Device>();
        var idle = new Device(new Guid("00000000-0000-0000-0000-000000000003"), 5, Active: false);
        order.Register(West.Id, West);
        order.Register(East.Id, East);
        order.Register(idle.Id, idle);
        CheckOffers(order, 2, West.Outlet);
        CheckOffers(order, 3, East.Outlet);
    }

    private static void CheckOffers(AirResponseOrder<Device> order, uint tick, int outlet)
    {
        var step = new FireSimStepCoordinator(12, 6);
        step.RestoreTick(tick);
        var backend = new Capture();
        var smoke = WildfireTransportFieldState.Empty with { Smoke = 4, SmokeContamination = 5 };
        var strip = new MistColumn[MistCurtain.Width];
        strip[2] = new(6, 7, WildfireTransportFieldState.Empty, smoke, false, true);
        var paid = new List<int>();
        for (int i = 0; i < order.Count; i++)
        {
            var device = order.At(i);
            if (!device.Active) continue;
            step.OfferFan(default, FanDraft.FullPower,
                [new(2, smoke), new(device.Outlet, WildfireTransportFieldState.Empty)], _ => { });
            step.OfferMist(default, strip, _ => paid.Add(device.Outlet));
        }
        step.Tick(backend);
        Assert.Equal([outlet], paid);
        Assert.Contains(new FireSimChange(outlet, SetSmoke: 2, SetSmokeContamination: 5), backend.Changes);
        Assert.Equal(4, backend.Changes.Length);
    }

    private sealed class Capture : IFireSimStepBackend
    {
        public FireSimChange[] Changes { get; private set; } = [];
        public void ResetDeltaCounter(uint tick) { }
        public void ApplyExternalChanges(uint tick, FireSimChange[] changes) => Changes = changes;
        public void Simulate(uint tick) { }
        public CellDelta[] ReadDeltas(uint tick) => [];
        public void SwapBuffers(uint tick) { }
    }
}
