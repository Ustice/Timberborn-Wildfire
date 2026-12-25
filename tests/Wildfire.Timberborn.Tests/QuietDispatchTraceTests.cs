#if WILDFIRE_QUIET_TRACE
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

[CollectionDefinition(nameof(QuietDispatchTrace), DisableParallelization = true)]
public sealed class QuietRecordingCollection { }

[Collection(nameof(QuietDispatchTrace))]
public sealed class QuietDispatchTraceTests
{
    [Fact]
    public void AFullRecordingRejectsOverflowWithoutOverwritingAnyPairs()
    {
        var path = Path.GetTempFileName();
        try
        {
            var trace = QuietDispatchTrace.Start();
            for (uint tick = 1; tick <= 4096; tick++)
            {
                trace.Measure(tick, 0.5);
                trace.Complete(tick, tick * 2);
            }
            Assert.Throws<InvalidOperationException>(() => trace.Measure(4097, 1));
            trace.Finish(path);
            var rows = File.ReadAllLines(path);
            Assert.Equal(4097, rows.Length);
            Assert.Equal("1\t2\t0.500", rows[1]);
            Assert.Equal("4096\t8192\t0.500", rows[^1]);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void OnlyTheObserverOwnsPairingAndEachRecordingStartsEmpty()
    {
        var path = Path.GetTempFileName();
        try
        {
            // FireSystem also runs outside a settlement, without a game update.
            var profile = new TimberbornStepProfile();
            profile.EndDelivery(null!, new GpuFireStepResult([], 10));
            profile.EndDelivery(null!, new GpuFireStepResult([], 11));
            Assert.Null(QuietDispatchTrace.Active);

            var trace = QuietDispatchTrace.Start();
            Assert.Throws<InvalidOperationException>(() => QuietDispatchTrace.Start());
            profile.EndDelivery(null!, new GpuFireStepResult([], 12));
            Assert.Throws<InvalidOperationException>(() => trace.Measure(13, 1));
            Assert.Throws<InvalidOperationException>(() => trace.Complete(13, 92));
            Assert.Throws<InvalidOperationException>(() => trace.Finish(path));
            trace.Complete(12, 91);
            Assert.Throws<InvalidOperationException>(() => trace.Complete(12, 91));
            trace.Finish(path);
            Assert.Null(QuietDispatchTrace.Active);
            Assert.Equal(["tick\tupdate\telapsed_ms", "12\t91\t0.000"], File.ReadAllLines(path));

            var next = QuietDispatchTrace.Start();
            Assert.Throws<InvalidOperationException>(() => trace.Finish(path));
            next.Measure(1, 0.1236);
            next.Complete(1, 4);
            next.Finish(path);
            Assert.Equal(["tick\tupdate\telapsed_ms", "1\t4\t0.124"], File.ReadAllLines(path));
        }
        finally { File.Delete(path); }
    }
}
#endif
