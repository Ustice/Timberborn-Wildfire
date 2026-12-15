using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed partial class NativeAshGrowthReadinessTests
{
    private sealed class Washout
    {
        private readonly Fixture _fixture = new();
        private readonly object _service, _producer;
        private readonly System.Reflection.MethodInfo _prepare;
        private readonly object?[] _args = [null, null];

        internal Washout(object water)
        {
            var ticks = NativePersistenceProxy.Create(NativeManagedTestContext.ProxyContracts.LoadNative("Timberborn.TickSystem")
                .GetType("Timberborn.TickSystem.ITickableSingletonService")!, (method, _) =>
                method.Name == "get_ParalleTicklIsFinished");
            _service = _fixture.New("Ash.TimberbornAshFieldService", new object?[] { null });
            Fixture.Set(_fixture.Runtime, "_ashFieldService", _service);
            Fixture.Set(_fixture.Field("_fireSystem")!, "_grid", new FireGrid(64, 64, 1));
            _producer = _fixture.New("Ash.TimberbornNativeAshWashout", _fixture.Runtime, water, null, ticks,
                _fixture.Resources, null, null);
            _prepare = Contract.GetMethod("TryPrepareWashout")!;
        }

        private Type Contract => _fixture.M("Resources.INativeAshWashoutProducer");
        internal string State => (string)Contract.GetMethod("DescribeState")!.Invoke(_producer, null)!;
        internal void Cursor(int cell) => Fixture.Set(_producer, "_lastCell", cell);
        internal void Sync(uint[] fields) => _fixture.Call(_service, "SyncFromTransportFields", 1u, fields, 0);

        internal void Poll()
        {
            if ((bool)_prepare.Invoke(_producer, _args)!) throw new InvalidOperationException("Dry ash washed away");
        }
    }

    [Fact]
    public void DryScanStartsAfterTheLastReceiptAndWrapsOnceEvenWhenThatDepositHasGone()
    {
        var visited = new List<int>();
        var water = NativePersistenceProxy.Create(NativeManagedTestContext.ProxyContracts.LoadNative("Timberborn.WaterSystem")
            .GetType("Timberborn.WaterSystem.IThreadSafeWaterMap")!, (method, args) =>
        {
            Assert.Equal("CellIsUnderwater", method.Name);
            visited.Add((int)args[0]!.GetType().GetProperty("x")!.GetValue(args[0])!);
            return false;
        });
        var scan = new Washout(water);
        uint clean = new WildfireTransportFieldState(0, 0, 0, 1, 0, false).Pack();
        uint dirty = new WildfireTransportFieldState(0, 0, 0, 2, 7, false).Pack();
        uint source = new WildfireTransportFieldState(0, 0, 0, 3, 7, true).Pack();
        scan.Sync([dirty, 0, clean, source, dirty, clean]);

        void Check(int cursor, params int[] order)
        {
            visited.Clear();
            scan.Cursor(cursor);
            scan.Poll();
            Assert.Equal(order, visited);
        }

        Check(-1, 0, 2, 4, 5);
        Check(2, 4, 5, 0, 2);
        Check(5, 0, 2, 4, 5);
        scan.Sync([0, clean, 0, dirty, source]);
        Check(2, 3, 1);
        Check(int.MaxValue, 1, 3);
        scan.Sync([]);
        Check(1);
    }

    [Fact]
    public void DryAshWashoutAvoidsPerDepositAllocations()
    {
        var map = NativeUniformWaterMap.Create(NativeManagedTestContext.ProxyContracts, 64, 64, 0, 0, 0);
        var scan = new Washout(map);

        long Measure(int count)
        {
            uint ashWord = new WildfireTransportFieldState(0, 0, 0, 2, 7, false).Pack();
            scan.Sync(Enumerable.Repeat(ashWord, count).ToArray());
            for (int i = 0; i < 8; i++) scan.Poll();
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 32; i++) scan.Poll();
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }

        var empty = Measure(0);
        var burned = Measure(4096);
        Assert.Contains("candidate_checks=163840", scan.State);
        Assert.True(burned <= empty + 4096, $"32 dry scans allocated {burned} bytes vs {empty} with no ash");
    }
}
