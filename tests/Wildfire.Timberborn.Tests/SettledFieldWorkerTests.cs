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
        });
        Assert.Null(fields);
        Assert.Equal(1, checks);
    }

    [Theory]
    [InlineData(768, 12, 2)]
    [InlineData(769, 2, 2)]
    [InlineData(4095, 12, 2)]
    [InlineData(8192, 7, 2)]
    [InlineData(4096, 8, 3)]
    [InlineData(4146, 12, 3)]
    [InlineData(4147, 12, 3)]
    public void BindingReadersCoverOnlyThePrefixAndLiveChecksRunOnceOnTheCaller(
        int count, int processors, int readers)
    {
        int owner = Environment.CurrentManagedThreadId;
        int checks = 0;
        using var started = new CountdownEvent(readers);
        int[] visits = new int[count + 1];
        int Read(int start, int end)
        {
            Assert.NotEqual(owner, Environment.CurrentManagedThreadId);
            started.Signal();
            Assert.InRange(end - start, count / readers, (count + readers - 1) / readers);
            for (int i = start; i < end; i++) Interlocked.Increment(ref visits[i]);
            return end - start;
        }

        var result = SettledFieldWorker.ReadBindings(count, processors, Read, () =>
        {
            Assert.Equal(owner, Environment.CurrentManagedThreadId);
            // An immediate join can inline a queued task on the test thread.
            Assert.True(started.Wait(TimeSpan.FromSeconds(5)));
            checks++;
        });
        Assert.Equal(1, checks);
        Assert.Equal(count, result);
        Assert.All(visits[..count], n => Assert.Equal(1, n));
        Assert.Equal(0, visits[count]);
    }

#if WILDFIRE_STEP_MESSAGES
    [Fact]
    public void TraceDistinguishesAQueuedReadOnTheCallerFromAnOverlappingWorker()
    {
        var trace = new BindingReadTrace();
        Assert.Contains("native_left=- native_right=-", trace.Describe(1));
        using var started = new ManualResetEventSlim();
        trace.Begin(1152);
        int inspected = SettledFieldWorker.ReadAlongside(() =>
        {
            trace.BeginRange(0, 384);
            started.Set();
            trace.EndRange(0, 384);
            return 4;
        }, () =>
        {
            trace.BeginLive();
            Assert.True(started.Wait(TimeSpan.FromSeconds(5)));
            trace.EndLive();
            trace.BeginRange(384, 768);
            trace.EndRange(384, 768);
            // Model another read inlined on this thread during the join.
            trace.BeginRange(768, 1152);
            trace.EndRange(768, 1152);
        });
        trace.End(inspected);
        var fields = trace.Describe(1000d / System.Diagnostics.Stopwatch.Frequency)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(item => item.Split('='))
            .ToDictionary(item => item[0], item => item[1]);
        Assert.Equal("4", fields["plant_parallel"]);
        Assert.EndsWith(",worker", fields["native_left"]);
        Assert.EndsWith(",caller", fields["native_middle"]);
        Assert.EndsWith(",caller", fields["native_right"]);
    }
#endif

    [Theory]
    [InlineData(769, 2)]
    [InlineData(4147, 3)]
    public void AFailedLiveReadDrainsAllBindingRangesInReverseLaunchOrder(int count, int readers)
    {
        using var release = new ManualResetEventSlim();
        var live = new InvalidOperationException("live");
        var left = new ArgumentException("left");
        var middle = new ArgumentException("middle");
        var right = new ArgumentException("right");
        int Read(int start, int end)
        {
            Assert.True(release.Wait(TimeSpan.FromSeconds(5)));
            throw start == 0 ? left : end == count ? right : middle;
        }

        var failure = Assert.Throws<AggregateException>(() =>
            SettledFieldWorker.ReadBindings(count, 12, Read, () =>
            {
                release.Set();
                throw live;
            }));

        Assert.Same(left, failure.InnerExceptions[1]);
        var inner = Assert.IsType<AggregateException>(failure.InnerExceptions[0]);
        if (readers == 3)
        {
            Assert.Same(middle, inner.InnerExceptions[1]);
            inner = Assert.IsType<AggregateException>(inner.InnerExceptions[0]);
        }
        Assert.Equal(new Exception[] { live, right }, inner.InnerExceptions);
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
        }));
        Assert.True(completed);
        if (failBodies && failFields)
            Assert.Equal(new Exception[] { bodyFailure, fieldFailure }, Assert.IsType<AggregateException>(failure).InnerExceptions);
        else Assert.Same(failBodies ? bodyFailure : fieldFailure, failure);
    }
}
