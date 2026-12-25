using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeCheckBufferTests
{
    [Fact]
    public void OnlyPublicationCanRetireThePreviousChecks()
    {
        var buffer = new NativeCheckBuffer<object>();
        object[] original = [new(), new()];
        var first = original[0];
        buffer.Publish(original, new object());
        var abandoned = buffer.CopyForRefresh(original);
        abandoned[0] = new();
        var next = buffer.CopyForRefresh(original);
        Assert.Same(first, next[0]);
        next[0] = new();
        Assert.Same(first, original[0]);
        buffer.Publish(next, new object());
        Assert.All(original, item => Assert.Null(item));
        buffer.Publish(next, new object()); // A matching walk can keep its rows.
        var copy = buffer.CopyForRefresh(next);
        Assert.Same(original, copy);
        Assert.Equal(next, copy);
        copy[1] = new(); // A late mismatch abandons the reused work array.
        var retry = buffer.CopyForRefresh(next);
        Assert.NotSame(copy, retry);
        Assert.Same(next[1], retry[1]);
        Assert.NotSame(copy[1], retry[1]);
    }

    [Fact]
    public void IndependentReadsNeverReleaseAnObserversLastGuardedArray()
    {
        var buffer = new NativeCheckBuffer<object>();
        object[] guarded = [new()];
        var before = guarded[0];
        buffer.Publish(guarded, new object());
        var save = buffer.CopyForRefresh(guarded);
        save[0] = new();
        buffer.Publish(save, dispatch: null);
        var resumed = buffer.CopyForRefresh(save);
        Assert.NotSame(guarded, resumed);
        buffer.Publish(resumed, new object());
        Assert.Same(before, guarded[0]);
        Assert.Same(save[0], resumed[0]);
        Assert.NotSame(save, buffer.CopyForRefresh(resumed));
    }

    [Fact]
    public void AnotherReadInTheSameDispatchCannotRetireEarlierChecks()
    {
        var buffer = new NativeCheckBuffer<object>();
        var dispatch = new object();
        object[] original = [new()];
        var first = original[0];
        buffer.Publish(original, dispatch);
        var next = buffer.CopyForRefresh(original);
        buffer.Publish(next, dispatch);
        Assert.NotSame(original, buffer.CopyForRefresh(next));
        Assert.Same(first, original[0]);
    }

    [Fact]
    public void WarmRefreshDoesNotAllocateAnOwnerArrayPerStep()
    {
        const int count = 4146;
        var buffer = new NativeCheckBuffer<object>();
        var current = Enumerable.Range(0, count).Select(_ => new object()).ToArray();
        buffer.Publish(current, new object());
        void Refresh()
        {
            var next = buffer.CopyForRefresh(current);
            next[0] = current[^1];
            buffer.Publish(next, new object());
            current = next;
        }
        Refresh();
        Refresh();
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 8; i++) Refresh();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.True(bytes < count * IntPtr.Size, $"Eight warm refreshes allocated {bytes} bytes");
    }
}
