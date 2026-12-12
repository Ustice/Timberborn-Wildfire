using static Wildfire.Timberborn.Tests.NativeSoilFixture;

namespace Wildfire.Timberborn.Tests;

// Drive the installed dependency queue synchronously. Parallelizer.Load
// requires a Unity player. No worker threads are started in the test host.
internal sealed class NativeTaskQueue
{
    internal readonly object Scheduler;
    private readonly object _ready;

    internal NativeTaskQueue()
    {
        Native.LoadNative("Microsoft.Extensions.ObjectPool");
        var snapshots = Proxy("Multithreading.ISnapshotCollector", method => method.Name == "get_IsCollecting"
            ? false : throw new NotSupportedException(method.Name));
        var pool = New("Multithreading.ScheduledTaskPool", snapshots);
        Scheduler = New("Multithreading.Parallelizer", pool);
        Set(Scheduler, "_mainThread", Thread.CurrentThread);
        _ready = Field(Scheduler, "_readyTasks");
    }

    internal void Schedule(object owner, string method, object[] inputs)
    {
        Call(Scheduler, "StartScheduling");
        Call(owner, method, inputs);
        Call(Scheduler, "StopScheduling");
        int count = 0;
        while ((int)Get(_ready, "Count") > 0)
        {
            if (++count > 10000) throw new InvalidOperationException("Native task graph did not settle.");
            var task = Call(Field(_ready, "_queue"), "Dequeue");
            Call(Scheduler, "ExecuteTask", task);
        }
        Assert.True(count > 0);
        Call(Scheduler, "ThrowIfAnyPendingTasks");
    }
}
