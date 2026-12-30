using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed class FireSimChangeQueueTests
{
    [Fact]
    public void CommitLeavesOverflowAheadOfEverythingAddedDuringUpload()
    {
        var queue = new FireSimChangeQueue();
        FireSimChange first = new(1, SetWater: 2);
        FireSimChange later = new(1, AddWater: 1);
        FireSimChange deferred = new(2, SetAshContamination: 4);
        foreach (var change in new FireSimChange[] { new(-1), first, later, new(3), deferred, new(4) })
            queue.Add(change);

        var batch = queue.PrepareBatch(3, 1);
        Assert.Equal(first, Assert.Single(batch.Changes));
        Assert.Equal(3, batch.IgnoredCount);
        queue.Add(new(-1));
        queue.Add(first);
        var retry = queue.PrepareBatch(3, 1);
        Assert.Throws<InvalidOperationException>(() => new FireSimChangeQueue().Consume(batch));
        queue.Consume(batch);
        Assert.Throws<InvalidOperationException>(() => queue.Consume(retry));

        Assert.Equal(4, queue.Count);
        var next = queue.PrepareBatch(3, int.MaxValue);
        Assert.Equal(1, next.IgnoredCount);
        Assert.Equal([later, deferred, first], next.Changes);
        queue.Consume(next);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public void AFullSoilBatchAllocatesOnlyTheUploadAndFixedBookkeeping()
    {
        const int count = 256;
        var queue = new FireSimChangeQueue();
        for (int i = 0; i < count; i++) queue.Add(new(i, SetAshContamination: 4));
        queue.PrepareBatch(count, count);
        long before = GC.GetAllocatedBytesForCurrentThread();
        var upload = new FireSimChange[count];
        long baseline = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(upload);

        before = GC.GetAllocatedBytesForCurrentThread();
        var batch = queue.PrepareBatch(count, count);
        long overhead = GC.GetAllocatedBytesForCurrentThread() - before - baseline;
        Assert.Equal(count, batch.Changes.Length);
        Assert.True(overhead < 1024, $"Preparing the queue added {overhead} bytes beyond the upload.");
    }
}
