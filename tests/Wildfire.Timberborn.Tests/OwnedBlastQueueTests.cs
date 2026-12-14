using UnityEngine;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Tests;

public sealed class OwnedBlastQueueTests
{
    [Fact]
    public void WorkerCleanupCanTransferAfterTheLossWhileSavingRemainsExcluded()
    {
        var resources = new NativeResourceTransaction();
        var native = new WorkerCleanup(resources);
        var queue = new OwnedBlastQueue(native, resources.RequireDispatchInProgress);
        resources.ExcludeSavesDuringDispatch(() =>
        {
            resources.TransferInventory(() =>
            {
                queue.TriggerBlastRadius(new(4, 5, 6), 1);
                queue.TriggerBlastRadius(new(8, 9, 6), 1);
                Assert.Throws<InvalidOperationException>(() => queue.Deliver());
                Assert.Empty(native.Calls);
            });
            queue.Deliver();
            queue.Deliver();
        });
        Assert.Equal(new[] { 4, 8 }, native.Calls);
        resources.ThrowIfSaveUnsafe();
    }

    private sealed class WorkerCleanup(NativeResourceTransaction resources) : ITimberbornNativeBlastRadiusApi
    {
        internal readonly List<int> Calls = new();

        public TimberbornNativeBlastRadiusResult TriggerBlastRadius(Vector3Int center, int radius)
        {
            Assert.Throws<InvalidOperationException>(resources.ThrowIfSaveUnsafe);
            resources.TransferInventory(() => Calls.Add(center.x));
            return new(1);
        }
    }
}
