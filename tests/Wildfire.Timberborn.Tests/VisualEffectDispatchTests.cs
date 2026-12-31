namespace Wildfire.Core.Tests;

public sealed class VisualEffectDispatchTests
{
    [Fact]
    public void DispatchKeepsTheOriginalListenersAndTheirOrder()
    {
        var calls = new List<string>();
        ITimberbornFireVisualEffectSink[] listeners =
            [new Listener("a", calls), null!, new EventsOnly("b", calls), new Listener("c", calls)];
        var sink = new TimberbornCompositeFireVisualEffectSink(listeners);
        Array.Clear(listeners);

        sink.BeginVisualEffectDispatch(19);
        sink.UpdateVisualEffect(new(24, 19, default, 0, 0, 0, 0, false));
        sink.CompleteVisualEffectDispatch(19);

        Assert.Equal(["a begin 19", "c begin 19", "a cell 24", "b cell 24", "c cell 24",
            "a end 19", "c end 19"], calls);
    }

    [Fact]
    public void DispatchDoesNotAllocatePerChangedCell()
    {
        var counter = new Counter();
        var sink = new TimberbornCompositeFireVisualEffectSink(counter);
        Dispatch();
        long start = GC.GetAllocatedBytesForCurrentThread();
        Dispatch();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.Equal(2048, counter.Calls);
        Assert.Equal(0, bytes);

        void Dispatch()
        {
            sink.BeginVisualEffectDispatch(19);
            for (int i = 0; i < 1024; i++) sink.UpdateVisualEffect(default);
            sink.CompleteVisualEffectDispatch(19);
        }
    }

    private sealed class Counter : ITimberbornFireVisualEffectSink
    {
        public int Calls { get; private set; }
        public void UpdateVisualEffect(TimberbornFireVisualEffectEvent effectEvent) => Calls++;
    }

    private class EventsOnly(string name, List<string> calls) : ITimberbornFireVisualEffectSink
    {
        protected void Record(string action) => calls.Add($"{name} {action}");
        public void UpdateVisualEffect(TimberbornFireVisualEffectEvent effectEvent) =>
            Record($"cell {effectEvent.CellIndex}");
    }

    private sealed class Listener(string name, List<string> calls) : EventsOnly(name, calls), ITimberbornFireVisualEffectDispatchSink
    {
        public void BeginVisualEffectDispatch(uint tick) => Record($"begin {tick}");
        public void CompleteVisualEffectDispatch(uint tick) => Record($"end {tick}");
    }
}
