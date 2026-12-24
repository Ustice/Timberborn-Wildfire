using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class SettledFieldWorkerTests
{
    [Fact]
    public void OnlyFieldsLeaveTheCallingThreadAndAChangedSiteReturnsToTheCaller()
    {
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int owner = Environment.CurrentManagedThreadId;
        int checks = 0;
        var fields = SettledFieldWorker.ReadAlongside<string?>(() =>
        {
            Assert.NotEqual(owner, Environment.CurrentManagedThreadId);
            started.Set();
            Assert.True(release.Wait(TimeSpan.FromSeconds(5)));
            return null;
        }, () =>
        {
            Assert.Equal(owner, Environment.CurrentManagedThreadId);
            Assert.True(started.Wait(TimeSpan.FromSeconds(5)));
            checks++;
            release.Set();
        }, out long duration);
        Assert.Null(fields);
        Assert.Equal(1, checks);
#if WILDFIRE_TEST_PLAYER
        Assert.Equal(0, duration);
#else
        Assert.True(duration >= 0);
#endif
    }

    [Theory]
    [InlineData(768)]
    [InlineData(769)]
    public void BindingReadersCoverOnlyThePrefixAndLiveChecksRunOnceOnTheCaller(int count)
    {
        int owner = Environment.CurrentManagedThreadId;
        int checks = 0;
        using var started = new CountdownEvent(2);
        int[] visits = new int[count + 1];
        int Read(int start, int end)
        {
            Assert.NotEqual(owner, Environment.CurrentManagedThreadId);
            started.Signal();
            Assert.True((start, end) == (0, count / 2) || (start, end) == (count / 2, count));
            for (int i = start; i < end; i++) Interlocked.Increment(ref visits[i]);
            return end - start;
        }

        var result = SettledFieldWorker.ReadHalves(count, Read, () =>
        {
            Assert.Equal(owner, Environment.CurrentManagedThreadId);
            // An immediate join can inline a queued task on the test thread.
            Assert.True(started.Wait(TimeSpan.FromSeconds(5)));
            checks++;
        });
        Assert.Equal(1, checks);
        Assert.Equal(count, result.Inspected);
        Assert.All(visits[..count], n => Assert.Equal(1, n));
        Assert.Equal(0, visits[count]);
#if WILDFIRE_TEST_PLAYER
        Assert.Equal(0, result.WorkerTicks);
#else
        Assert.True(result.WorkerTicks >= 0);
#endif
    }

    [Fact]
    public void AFailedLiveReadDrainsBothBindingRangesAndPreservesAllThreeFailures()
    {
        using var release = new ManualResetEventSlim();
        var live = new InvalidOperationException("live");
        var left = new ArgumentException("left");
        var right = new ArgumentException("right");
        int Range(Exception error)
        {
            Assert.True(release.Wait(TimeSpan.FromSeconds(5)));
            throw error;
        }

        var failure = Assert.Throws<AggregateException>(() =>
            SettledFieldWorker.ReadHalves(769, (start, _) => Range(start == 0 ? left : right), () =>
            {
                release.Set();
                throw live;
            }));

        var inner = Assert.IsType<AggregateException>(failure.InnerExceptions[0]);
        Assert.Equal(new Exception[] { live, right }, inner.InnerExceptions);
        Assert.Same(left, failure.InnerExceptions[1]);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void BothReadsEndBeforeAnyFailureEscapes(bool failBodies, bool failFields)
    {
        var bodyFailure = new InvalidOperationException("body");
        var fieldFailure = new ArgumentException("field");
        using var release = new ManualResetEventSlim();
        bool completed = false;
        var failure = Record.Exception(() => SettledFieldWorker.ReadAlongside(() =>
        {
            Assert.True(release.Wait(TimeSpan.FromSeconds(5)));
            completed = true;
            return failFields ? throw fieldFailure : 0;
        }, () =>
        {
            release.Set();
            if (failBodies) throw bodyFailure;
        }, out _));
        Assert.True(completed);
        if (failBodies && failFields)
            Assert.Equal(new Exception[] { bodyFailure, fieldFailure }, Assert.IsType<AggregateException>(failure).InnerExceptions);
        else Assert.Same(failBodies ? bodyFailure : fieldFailure, failure);
    }
}
