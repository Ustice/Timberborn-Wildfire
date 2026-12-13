using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeBoundaryFireUpdateTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void RestoringAPartialIntervalKeepsTheSameFireStepsAtEveryLaterNativeTick(int saveAfter)
    {
        var uninterrupted = new TimberbornFixedCadenceFireDispatcher(new(new TimberbornIncompleteDispatchTests.Simulator()));
        var restored = new TimberbornFixedCadenceFireDispatcher(new(new TimberbornIncompleteDispatchTests.Simulator()));
        var interval = TimeSpan.FromMilliseconds(600);
        for (int i = 1; i <= saveAfter; i++) uninterrupted.Update(new(i, interval));
        restored.RestorePhase(uninterrupted.Remainder);
        for (int i = 1; i <= 200; i++)
        {
            var control = uninterrupted.Update(new(saveAfter + i, interval));
            var replay = restored.Update(new(i, interval));
            Assert.Equal(control.DidDispatch, replay.DidDispatch);
            Assert.Equal(control.DidDispatch, (saveAfter + i) * 3 / 5 != (saveAfter + i - 1) * 3 / 5);
            Assert.Equal(uninterrupted.Remainder, restored.Remainder);
        }
    }

    [Fact]
    public void InvalidOrLatePhaseCannotInjectAnExtraFireStep()
    {
        var clock = new TimberbornFixedCadenceFireDispatcher(new(new TimberbornIncompleteDispatchTests.Simulator()));
        Assert.Throws<InvalidOperationException>(() => clock.RestorePhase(TimeSpan.FromTicks(-1)));
        Assert.Throws<InvalidOperationException>(() => clock.RestorePhase(TimeSpan.FromSeconds(1)));
        clock.Update(new(1, TimeSpan.FromMilliseconds(600)));
        Assert.Throws<InvalidOperationException>(() => clock.RestorePhase(TimeSpan.Zero));
        Assert.Equal(TimeSpan.FromMilliseconds(600), clock.Remainder);
    }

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
