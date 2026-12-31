using Wildfire.Core;
using static Wildfire.Timberborn.Tests.NativeSoilFixture;
using static Wildfire.Timberborn.Tests.NativeWashoutPond;
using Fixture = Wildfire.Timberborn.Tests.NativeAshGrowthReadinessTests.Fixture;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeAshFieldWashoutTests
{
    private sealed class Washout
    {
        private readonly Fixture _fixture = new();
        private readonly object _service, _producer;
        private delegate bool TryPrepare(out FireSimAshWashoutInput input, out Action<FireSimAshWashoutReceipt> commit);
        private readonly TryPrepare _prepare;
        private readonly List<string> _messages = new();

        internal Washout(object water, object? index = null, object? saved = null)
        {
            var ticks = New("TickSystem.TickableSingletonService", null, null, null, null, null);
            Set(ticks, "<ParalleTicklIsFinished>k__BackingField", true);
            _service = _fixture.New("Ash.TimberbornAshFieldService", new object?[] { null });
            Fixture.Set(_fixture.Runtime, "_ashFieldService", _service);
            Fixture.Set(_fixture.Runtime, "_logSink", _fixture.Proxy("Runtime.ITimberbornFireLogSink", (_, args) =>
            {
                _messages.Add((string)args[0]!);
                return null;
            }));
            Fixture.Set(_fixture.Field("_fireSystem")!, "_grid", Grid);
            var loader = saved is null ? null : New("WorldPersistence.WorldSingletonLoader",
                Proxy("WorldPersistence.ISerializedWorldSupplier", _ => saved));
            _producer = _fixture.New("Ash.TimberbornNativeAshWashout", _fixture.Runtime, water, index, ticks,
                _fixture.Resources, null, loader);
            if (saved is not null) Call(_producer, "Load");
            _prepare = Contract.GetMethod("TryPrepareWashout")!.CreateDelegate<TryPrepare>(_producer);
        }

        private Type Contract => _fixture.M("Resources.INativeAshWashoutProducer");
        internal string State => (string)Contract.GetMethod("DescribeState")!.Invoke(_producer, null)!;
        internal void Cursor(int cell) => Fixture.Set(_producer, "_lastCell", cell);
        internal void Sync(uint[] fields) => _fixture.Call(_service, "SyncFromTransportFields", 1u, fields, 0);

        internal Action<FireSimAshWashoutReceipt> Prepare(int cell, byte requested)
        {
            Assert.True(_prepare(out var input, out var commit));
            Assert.Equal(new FireSimAshWashoutInput(cell, requested), input);
            return commit;
        }

        internal object Save()
        {
            var world = EmptyWorld();
            Call(_producer, "Save", New("WorldPersistence.SingletonSaver", world));
            return world;
        }

        internal void ExpectTrace(string message)
        {
            if (_fixture.Runtime.GetType().GetProperty("StageLog", Flags) is null) Assert.Empty(_messages);
            else Assert.Equal(message, Assert.Single(_messages));
        }

        internal void Poll()
        {
            if (_prepare(out _, out _)) throw new InvalidOperationException("Dry ash washed away");
        }
    }

    [Fact]
    public void IncomingWaterWashesTheNextDepositAndChargesOnlyRemovedTaintedUnits()
    {
        var pond = new NativeWashoutPond();
        var scan = new Washout(pond.Map, pond.Index);
        uint clean = new WildfireTransportFieldState(0, 0, 0, 1, 0, false).Pack();
        uint dirty = new WildfireTransportFieldState(0, 0, 0, 3, 7, false).Pack();
        scan.Sync([0, dirty, 0, clean]);
        scan.Poll();
        pond.SetDepth(1, .5f);
        pond.SetDepth(3, 1);
        var first = scan.Prepare(1, 3);
        Assert.Equal(0, pond.Read(1, "Contamination"));
        first(new(1, 3, 2, 7));
        Assert.Equal(.08f, pond.Read(1, "Contamination"), 5);
        Assert.Equal(.5f, pond.Read(1, "WaterDepth"));
        Assert.Throws<InvalidOperationException>(() => first(new(1, 3, 2, 7)));

        scan.ExpectTrace("wildfire_ash_washout cell=1 units=2 band=7 volume=0.04");

        // Native singleton reload with one contaminated unit still on the first tile.
        uint remaining = new WildfireTransportFieldState(0, 0, 0, 1, 7, false).Pack();
        scan = new Washout(pond.Map, pond.Index, scan.Save());
        scan.Sync([0, remaining, 0, clean]);
        scan.Prepare(3, 1)(new(3, 1, 1, 0));
        Assert.Equal(0, pond.Read(3, "Contamination"));
        scan.Sync([0, remaining]);
        scan.Prepare(1, 1)(new(1, 1, 0, 0));
        Assert.Equal(.08f, pond.Read(1, "Contamination"), 5);
        pond.SetDepth(1, 0);
        scan.Poll();
        scan.ExpectTrace("wildfire_ash_washout cell=3 units=1 band=0 volume=0");
    }

    [Fact]
    public void ReloadResumesAboveTheRiverWithoutChargingTheSameWaterTwice()
    {
        var pond = NativeWashoutPond.Stacked();
        var scan = new Washout(pond.Map, pond.Index);
        var ash = new uint[Grid.CellCount];
        ash[River] = ash[DryLedge] = ash[UpperPool] = new WildfireTransportFieldState(0, 0, 0, 3, 7, false).Pack();
        scan.Sync(ash);
        scan.Prepare(River, 3)(new(River, 3, 1, 7));
        Assert.Equal(0, pond.Read(UpperPool, "Contamination"));

        // A partial removal leaves the first tile eligible. Skip it on reload
        // and ignore the dry ledge between the two wet levels.
        scan = new Washout(pond.Map, pond.Index, scan.Save());
        ash[River] = new WildfireTransportFieldState(0, 0, 0, 2, 7, false).Pack();
        scan.Sync(ash);
        scan.Prepare(UpperPool, 3)(new(UpperPool, 3, 2, 7));
        Assert.Equal(.02f / 1.5f, pond.Read(River, "Contamination"), 6);
        Assert.Equal(.04f / .5f, pond.Read(UpperPool, "Contamination"), 6);
        Assert.Equal(1.5f, pond.Read(River, "WaterDepth"));
        Assert.Equal(.5f, pond.Read(UpperPool, "WaterDepth"));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(.25f)]
    public void ChangedUpperPoolCannotRedirectADoseOrRetryAfterRefilling(float depth)
    {
        var pond = NativeWashoutPond.Stacked();
        var scan = new Washout(pond.Map, pond.Index);
        var ash = new uint[Grid.CellCount];
        ash[UpperPool] = new WildfireTransportFieldState(0, 0, 0, 3, 7, false).Pack();
        scan.Sync(ash);
        var commit = scan.Prepare(UpperPool, 3);
        pond.SetDepth(UpperPool, depth);
        Assert.Throws<InvalidOperationException>(() => commit(new(UpperPool, 3, 2, 7)));
        pond.SetDepth(UpperPool, .5f);
        Assert.Throws<InvalidOperationException>(() => commit(new(UpperPool, 3, 2, 7)));
        Assert.Equal(0, pond.Read(UpperPool, "Contamination"));
        Assert.Equal(0, pond.Read(River, "Contamination"));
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

        const int warmup = 8, polls = 32, deposits = 4096, batches = 3;
        long Measure(int count)
        {
            uint ashWord = new WildfireTransportFieldState(0, 0, 0, 2, 7, false).Pack();
            scan.Sync(Enumerable.Repeat(ashWord, count).ToArray());
            for (int i = 0; i < warmup; i++) scan.Poll();

            // Measure sustained per-deposit work. An isolated runtime allocation
            // can exceed this budget in a single window of an otherwise dry run.
            Span<long> samples = stackalloc long[batches];
            for (int batch = 0; batch < batches; batch++)
            {
                long start = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < polls; i++) scan.Poll();
                samples[batch] = GC.GetAllocatedBytesForCurrentThread() - start;
            }
            samples.Sort();
            return samples[batches / 2];
        }

        var empty = Measure(0);
        var burned = Measure(deposits);
        Assert.Contains($"candidate_checks={deposits * (warmup + polls * batches)}", scan.State);
        Assert.True(burned <= empty + 4096, $"Median of {batches} batches of {polls} dry scans allocated {burned} bytes vs {empty} with no ash");
    }
}
