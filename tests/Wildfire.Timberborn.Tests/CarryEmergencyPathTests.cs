using System.Reflection;
using static Wildfire.Timberborn.Tests.NativeCarryActor;

namespace Wildfire.Timberborn.Tests;

// Exercise the installed component cache, native persistence and path event.
// No navigation or world position needs to be simulated before the first tick.
public sealed class CarryEmergencyPathTests
{
    [Fact]
    public void OrdinaryAdultsNeverSubscribeToThePrototypeOrEnterItsBuildCheck()
    {
        using var actor = new NativeCarryActor(false);
        actor.Call("InitializeEntity");
        actor.Call("BeforeBehaviorTick");
        Assert.Equal("Inactive", actor.Phase);
        Assert.Null(actor.Paths);
        Assert.Null(Field(actor.Session, "_access"));
        actor.Call("DeleteEntity");
        Assert.Null(actor.Paths);
    }

    [Fact]
    public void RestoredOwnerRoundTripsWithoutAdmissionsAndRejectsForeignOwnership()
    {
        using var actor = new NativeCarryActor(false);
        actor.LoadHeld();
        var save = actor.Save();
        actor.Call("Tick", .25f);
        actor.Load(save);
        Assert.Equal("Holding", actor.Phase);
        var state = Field(actor.Emergency, "_state")!;
        Assert.Equal(.09375f, state.GetType().GetProperty("Hours")!.GetValue(state));
        Assert.Equal("AwaitingDelivery", state.GetType().GetProperty("Reason")!.GetValue(state)!.ToString());
        Assert.Single(actor.Paths!.GetInvocationList());

        Set(actor.Manager, "_runningExecutor", actor.Delivery);
        var failure = Assert.Throws<TargetInvocationException>(() => actor.Save());
        Assert.IsType<InvalidOperationException>(failure.InnerException);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SavedEmergencyGuardsTheWalkerBeforePostLoadWithOrWithoutAdmissions(bool enabled)
    {
        using var actor = new NativeCarryActor(enabled);
        Assert.Equal(enabled, actor.Paths != null);
        actor.LoadHeld();
        Assert.Equal("Holding", actor.Phase);
        Assert.Single(actor.Paths!.GetInvocationList());
        Assert.True(actor.MoverEnabled);
        actor.Paths.DynamicInvoke(actor.Walker, null);
        Assert.False(actor.MoverEnabled);
        actor.Call("PostLoadEntity");
        actor.Call("DeleteEntity");
        Assert.Null(actor.Paths);
    }
}
