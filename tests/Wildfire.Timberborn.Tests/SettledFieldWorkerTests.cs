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
        Assert.True(duration >= 0);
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
