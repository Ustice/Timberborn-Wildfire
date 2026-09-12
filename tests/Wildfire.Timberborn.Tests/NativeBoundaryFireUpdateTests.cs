using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeBoundaryFireUpdateTests
{
    [Fact]
    public void MasterDisableDiscardsDeferredCadenceWithoutAConversionOrCatchUpTick()
    {
        bool enabled = true;
        var simulator = new TimberbornIncompleteDispatchTests.Simulator();
        var cadence = new TimberbornFixedCadenceFireDispatcher(new TimberbornFireSystem(simulator),
            TimberbornFireCadence.Default, NullTimberbornFireLogSink.Instance, () => enabled);
        var queue = new TimberbornNativeBoundaryFireUpdates();
        void Dispatch(TimberbornFireUpdate update) => cadence.Update(update);
        queue.Update(new(1, TimeSpan.FromSeconds(.9)), true, Dispatch);
        enabled = false;
        queue.Update(new(2, TimeSpan.FromSeconds(.2)), false, Dispatch);
        queue.Flush(Dispatch);
        Assert.Equal(0, simulator.Swaps);
        enabled = true;
        queue.Update(new(3, TimeSpan.FromSeconds(.9)), false, Dispatch);
        Assert.Equal(0, simulator.Swaps);
        queue.Update(new(4, TimeSpan.FromSeconds(.1)), false, Dispatch);
        Assert.Equal(1, simulator.Swaps);
    }

    [Fact]
    public void SettledFlushPreservesExistingCadenceAndCannotReplayElapsedTime()
    {
        var simulator = new TimberbornIncompleteDispatchTests.Simulator();
        var cadence = new TimberbornFixedCadenceFireDispatcher(new TimberbornFireSystem(simulator));
        var queue = new TimberbornNativeBoundaryFireUpdates();
        void Dispatch(TimberbornFireUpdate update) => cadence.Update(update);
        queue.Update(new(1, TimeSpan.FromSeconds(.4)), true, Dispatch);
        queue.Update(new(2, TimeSpan.FromSeconds(.4)), true, Dispatch);
        queue.Update(new(2, TimeSpan.FromSeconds(.4)), true, Dispatch); // Duplicate frame is not more time.
        Assert.Equal(0, simulator.Swaps);
        queue.Flush(Dispatch);
        queue.Flush(Dispatch);
        Assert.Equal(0, simulator.Swaps);
        queue.Update(new(3, TimeSpan.FromSeconds(.2)), true, Dispatch);
        queue.Flush(Dispatch);
        Assert.Equal(1, simulator.Swaps);
        queue.Update(new(4, TimeSpan.FromSeconds(.5)), false, Dispatch);
        queue.Update(new(5, TimeSpan.FromSeconds(.5)), true, Dispatch);
        queue.Flush(Dispatch);
        Assert.Equal(2, simulator.Swaps);
    }

    [Fact]
    public void LosingTheNeedForANativeWindowReturnsPendingTimeToOrdinaryDispatch()
    {
        var queue = new TimberbornNativeBoundaryFireUpdates();
        var updates = new List<TimberbornFireUpdate>();
        queue.Update(new(1, TimeSpan.FromSeconds(.7)), true, updates.Add);
        queue.Update(new(2, TimeSpan.FromSeconds(.3)), false, updates.Add);
        queue.Flush(updates.Add);
        Assert.Equal(new(2, TimeSpan.FromSeconds(1)), Assert.Single(updates));
        queue.Update(new(3, TimeSpan.FromSeconds(.9)), true, updates.Add);
        queue.Clear(); // World unload cannot transfer time to its replacement.
        queue.Flush(updates.Add);
        Assert.Single(updates);
    }
}
