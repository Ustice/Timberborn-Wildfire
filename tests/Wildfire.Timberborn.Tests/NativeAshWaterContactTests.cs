using System.Collections;
using System.Reflection;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeAshWaterContactTests
{
    [Theory]
    [InlineData(false, 0f, null)]
    [InlineData(true, 0f, "CleanWater")]
    [InlineData(true, .2f, "BadwaterOrContaminatedWater")]
    public void OnlyCurrentLiquidContactProducesWashout(bool underwater, float contamination, string? kind)
    {
        var f = new Fixture { Underwater = underwater, Contamination = contamination };
        var result = f.Read(1, 1);
        Assert.Equal(1, f.WaterReads);
        Assert.Equal((0, 0, 1), f.Position);
        if (kind is null) { Assert.Empty(result); Assert.Equal(0, f.ContaminationReads); return; }
        Assert.Single(result);
        Assert.Equal(kind, result[1]!.GetType().GetProperty("Kind")!.GetValue(result[1])!.ToString());
    }

    [Fact]
    public void RecedingWaterIsObservedWithoutAWorldReload()
    {
        var f = new Fixture { Underwater = true };
        Assert.Single(f.Read(1));
        f.Underwater = false;
        Assert.Empty(f.Read(1));
        Assert.Equal(2, f.WaterReads);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(-.1f)]
    [InlineData(1.1f)]
    public void InvalidNativeContaminationCannotPublishAContact(float contamination)
    {
        var f = new Fixture { Underwater = true, Contamination = contamination };
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => f.Read(1)).InnerException);
    }

    [Fact]
    public void ParallelTickStartingDuringReadRejectsTheWholeObservation()
    {
        var f = new Fixture { Underwater = true };
        f.AfterWaterRead = () => f.Settled = false;
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => f.Read(1)).InnerException);
    }

    [Fact]
    public void WrongThreadIsRejectedBeforeReadingNativeWater()
    {
        var f = new Fixture { Underwater = true };
        Exception? failure = null;
        var thread = new Thread(() => { try { f.Read(1); } catch (Exception exception) { failure = exception; } });
        thread.Start(); thread.Join();
        Assert.IsType<InvalidOperationException>(Assert.IsType<TargetInvocationException>(failure).InnerException);
        Assert.Equal(0, f.WaterReads);
    }

    private sealed class Fixture
    {
        private readonly object _provider;
        internal bool Underwater, Settled = true;
        internal float Contamination;
        internal int WaterReads, ContaminationReads;
        internal (int, int, int) Position;
        internal Action? AfterWaterRead;

        internal Fixture()
        {
            var native = NativeManagedTestContext.ProxyContracts;
            var water = NativePersistenceProxy.Create(native.LoadNative("Timberborn.WaterSystem")
                .GetType("Timberborn.WaterSystem.IThreadSafeWaterMap")!, (method, args) =>
            {
                if (method.Name == "CellIsUnderwater")
                {
                    WaterReads++;
                    var position = args[0]!;
                    int Coordinate(string name) => (int)position.GetType().GetProperty(name)!.GetValue(position)!;
                    Position = (Coordinate("x"), Coordinate("y"), Coordinate("z"));
                    AfterWaterRead?.Invoke();
                    return Underwater;
                }
                if (method.Name == "ColumnContamination") { ContaminationReads++; return Contamination; }
                throw new InvalidOperationException(method.Name);
            });
            var ticks = NativePersistenceProxy.Create(native.LoadNative("Timberborn.TickSystem")
                .GetType("Timberborn.TickSystem.ITickableSingletonService")!, (method, _) => method.Name switch
                {
                    "get_IsStartingParallelTick" => !Settled,
                    "get_ParalleTicklIsFinished" => Settled,
                    _ => throw new InvalidOperationException(method.Name)
                });
            _provider = Activator.CreateInstance(native.LoadMod()
                .GetType("Wildfire.Timberborn.Ash.TimberbornAshWaterContactProvider")!, water, ticks)!;
        }

        internal IDictionary Read(params int[] cells) => (IDictionary)_provider.GetType()
            .GetMethod("Read", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(_provider, [new FireGrid(1, 1, 2), cells])!;
    }
}
