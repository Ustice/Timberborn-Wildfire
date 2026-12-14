using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class ChangeSignalTests
{
    [Fact]
    public void ReadersCanObserveAtDifferentRatesWithoutDrainingOtherReaders()
    {
        var source = new ChangeSignal();
        var fast = source.Observe();
        var slow = source.Observe();
        source.Notify();
        source.Notify();
        Assert.False(fast.Matches(source));
        fast = source.Observe();
        Assert.True(fast.Matches(source));
        Assert.False(slow.Matches(source));
        slow = source.Observe();
        Assert.True(slow.Matches(source));
    }

    [Fact]
    public void AFailedAttemptAndAnEventDuringARetryBothStayVisible()
    {
        var source = new ChangeSignal();
        var accepted = source.Observe();
        source.Notify();
        _ = source.Observe(); // abandoned walk
        Assert.False(accepted.Matches(source));
        var retry = source.Observe();
        source.Notify();
        accepted = retry;
        Assert.False(accepted.Matches(source));
        Assert.True(source.Observe().Matches(source));
    }

    [Fact]
    public void ANewBindingAlwaysRequiresAFreshReadEvenAtTheSameRevision()
    {
        var original = new ChangeSignal();
        var replacement = new ChangeSignal();
        Assert.False(default(ChangeSignal.Stamp).Matches(original));
        Assert.False(original.Observe().Matches(replacement));
        original.Notify();
        replacement.Notify();
        Assert.False(original.Observe().Matches(replacement));
    }
}
