using System.Reflection;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeYieldCaptureTests
{
    [Theory]
    [InlineData("Gatherable")]
    [InlineData("Cuttable")]
    public void NativeDebitAfterRemovalCannotCrashWorldCaptureOrRecreateYield(string family)
    {
        using var native = new NativePartialYieldFixture(family);
        var provider = native.ModType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider");
        const BindingFlags methods = BindingFlags.Static | BindingFlags.NonPublic;
        var capture = provider.GetMethod("CaptureNamedYield", methods)!;
        var compare = provider.GetMethod("SameNamedYieldReading", methods)!;
        var role = Enum.Parse(capture.GetParameters()[1].ParameterType, family);
        object Read() => capture.Invoke(null, [native.Yielder, role, false])!;
        bool Matches(object saved) => (bool)compare.Invoke(null, [saved, native.Yielder, role, false])!;
        var ripe = Read();
        native.YielderType.GetMethod("RemoveRemainingYield")!.Invoke(native.Yielder, null);
        native.Decrease(1);
        Assert.Equal(-1, native.Current);
        Assert.False(Matches(ripe));
        var depleted = Read();
        Assert.Equal(0, depleted.GetType().GetProperty("ActualAmount")!.GetValue(depleted));
        Assert.Equal("Carrot", depleted.GetType().GetProperty("ActualGoodId")!.GetValue(depleted));
        Assert.True(Matches(depleted));
        Assert.Equal("NoYield", native.Status(native.Apply(1, family)));
        if (native.HasPersistenceFlag)
        {
            Assert.Equal(5, native.Quantity(native.SaveLoad(corrected: false)));
            Assert.Equal(0, native.Quantity(native.SaveLoad()));
        }
        Assert.Equal(-1, native.RawQuantity(native.Yielder));
        native.YielderType.GetMethod("ResetYield")!.Invoke(native.Yielder, null);
        Assert.False(Matches(depleted));
        Assert.True(Matches(ripe));
    }
}
