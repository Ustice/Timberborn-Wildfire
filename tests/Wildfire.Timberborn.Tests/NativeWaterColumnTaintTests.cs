using System.Reflection;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Tests;

// Actual native column values and TickOnlyArray access gates; no live world or ash debit is claimed.
public sealed class NativeWaterColumnTaintTests
{
    [Fact]
    public void CurrentWaterAssemblySetCanPrepareWashoutBeforeDispatch()
    {
        var type = NativeManagedTestContext.ProxyContracts.LoadMod()
            .GetType("Wildfire.Timberborn.Compatibility.TimberbornNativeWaterTaint")!;
        var supported = type.GetProperty("Supported", BindingFlags.NonPublic | BindingFlags.Static)!;
        Assert.Equal(true, supported.GetValue(null));
    }

    [Theory]
    [InlineData(.01f, 0f)]
    [InlineData(1f, .99f)]
    [InlineData(1f, 1f)]
    public void WashoutSaturatesExistingWaterWithoutChangingOtherColumnFields(float depth, float contamination)
    {
        var f = new Fixture(depth, contamination: contamination);
        object before = f.Column;
        var write = f.PrepareSaturating(.06f);
        Assert.Equal(before, f.Column);
        write();
        Assert.Equal(1f, f.Contamination);
        var expected = before;
        expected.GetType().GetField("Contamination")!.SetValue(expected, 1f);
        Assert.Equal(expected, f.Column);
        Assert.Throws<InvalidOperationException>(write);
    }

    [Theory]
    [InlineData(1f, 0f, 0f, .2f, .2f)]
    [InlineData(1f, .5f, .5f, .15f, .6f)]
    public void ChangesOnlyContaminationAndPreservesPhysicalColumnVolume(float depth, float overflow,
        float contamination, float dose, float expected)
    {
        var f = new Fixture(depth, overflow, contamination);
        object before = f.Column;
        var write = f.Prepare(dose);
        Assert.Equal(before, f.Column);
        var guard = new NativeResourceTransaction();
        guard.TransferInventory(write);
        foreach (var field in f.Column.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public))
            if (field.Name != "Contamination") Assert.Equal(field.GetValue(before), field.GetValue(f.Column));
        Assert.InRange(f.Contamination, expected - .000001f, expected + .000001f);
        Assert.Throws<InvalidOperationException>(write);
    }

    [Fact]
    public void ChangedColumnOrClosedNativeEditWindowPreventsWrite()
    {
        var changed = new Fixture();
        var write = changed.Prepare(.2f);
        changed.Set("WaterDepth", .5f);
        Assert.Throws<InvalidOperationException>(write);
        Assert.Equal(0, changed.Contamination);

        var racing = new Fixture();
        write = racing.Prepare(.2f);
        racing.Ticks.Finished = false;
        Assert.Throws<InvalidOperationException>(write);
        Assert.Equal(0, racing.Contamination);
        Assert.Throws<TargetInvocationException>(() => racing.Prepare(.2f));
    }

    [Theory]
    [InlineData(0f, 0f, .1f)]
    [InlineData(.1f, 0f, .2f)]
    [InlineData(1f, 1f, .1f)]
    public void DryOrInsufficientCleanVolumeRejectsBeforeMutation(float depth, float contamination, float dose)
    {
        var f = new Fixture(depth, contamination: contamination);
        var before = f.Column;
        var error = Assert.Throws<TargetInvocationException>(() => f.Prepare(dose));
        Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.Equal(before, f.Column);
    }

    private sealed class Fixture
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private readonly Array _columns;
        private readonly object _access;
        internal WaterColumnTickProbe Ticks { get; }
        internal object Column => _columns.GetValue(0)!;
        internal float Contamination => (float)Column.GetType().GetField("Contamination")!.GetValue(Column)!;
        internal Fixture(float depth = 1, float overflow = 0, float contamination = 0)
        {
            var native = NativeManagedTestContext.ProxyContracts;
            var tickAssembly = native.LoadNative("Timberborn.TickSystem");
            var proxy = DispatchProxy.Create(tickAssembly.GetType("Timberborn.TickSystem.ITickableSingletonService")!, typeof(WaterColumnTickProbe));
            Ticks = (WaterColumnTickProbe)proxy;
            var service = Activator.CreateInstance(tickAssembly.GetType("Timberborn.TickSystem.TickOnlyArrayService")!, proxy)!;
            var columnType = native.LoadNative("Timberborn.WaterSystem").GetType("Timberborn.WaterSystem.WaterColumn")!;
            var arrayType = tickAssembly.GetType("Timberborn.TickSystem.TickOnlyArray`1")!.MakeGenericType(columnType);
            var storage = Activator.CreateInstance(arrayType, 1, service)!;
            // Exclusive native test storage. Production accesses this through public GetSpan only.
            _columns = (Array)arrayType.GetField("_array", Flags)!.GetValue(storage)!;
            _columns.SetValue(Activator.CreateInstance(columnType, 4, 5), 0);
            Set("WaterDepth", depth); Set("OldWaterDepth", depth / 2); Set("Overflow", overflow); Set("Contamination", contamination);
            var accessType = native.LoadMod().GetType("Wildfire.Timberborn.Compatibility.TimberbornWaterColumnTaint")!;
            _access = accessType.GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [storage])!;
        }
        internal void Set(string field, float value)
        {
            var column = Column;
            column.GetType().GetField(field)!.SetValue(column, value);
            _columns.SetValue(column, 0);
        }
        internal Action Prepare(float dose) => (Action)_access.GetType().GetMethod("Prepare", Flags)!.Invoke(_access, [0, dose])!;
        internal Action PrepareSaturating(float dose) => (Action)_access.GetType().GetMethod("PrepareSaturating", Flags)!.Invoke(_access, [0, dose])!;
    }
}

public class WaterColumnTickProbe : DispatchProxy
{
    internal bool Finished = true;
    protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
    {
        "get_ParalleTicklIsFinished" => Finished,
        "get_IsStartingParallelTick" => false,
        _ => throw new NotSupportedException(method.Name),
    };
}
