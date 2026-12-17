using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class ChangeInboxTests
{
    [Fact]
    public void AKeyCanRecurWhileThePreviousBatchIsBeingProcessed()
    {
        var inbox = new ChangeInbox<Guid>();
        var key = Guid.NewGuid();
        inbox.Notify(key);
        inbox.Notify(key);
        var first = inbox.Drain();
        inbox.Notify(key);
        inbox.Notify(Guid.Empty);
        Assert.Equal(key, Assert.Single(first));
        Assert.Equal(new[] { Guid.Empty, key }, inbox.Drain().Order());
        Assert.Empty(inbox.Drain());
    }

    [Fact]
    public async Task ConcurrentProducersCannotLoseDistinctKeysAcrossDrains()
    {
        var inbox = new ChangeInbox<int>();
        var expected = Enumerable.Range(0, 1024).ToArray();
        var producer = Task.Run(() => Parallel.ForEach(expected, inbox.Notify));
        var seen = new List<int>();
        while (!producer.IsCompleted)
        {
            seen.AddRange(inbox.Drain());
            await Task.Yield();
        }
        await producer;
        seen.AddRange(inbox.Drain());
        Assert.Equal(expected, seen.Order());
    }
}
