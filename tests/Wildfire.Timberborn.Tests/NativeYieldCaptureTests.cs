using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeYieldCaptureTests
{
    [Fact]
    public void ScavengingAndRebindingInvalidateTheRetainedRuinYield()
    {
        using var native = new NativePartialYieldFixture("Ruin");
        var provider = native.ModType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider");
        var entityType = native.Type("Timberborn.EntitySystem", "Timberborn.EntitySystem.EntityComponent");
        var entity = RuntimeHelpers.GetUninitializedObject(entityType);
        const string assembly = "Timberborn.BaseComponentSystem";
        var cache = RuntimeHelpers.GetUninitializedObject(native.Type(assembly, assembly + ".ComponentCache"));
        var components = new List<object> { entity, native.Yielder };
        NativePartialYieldFixture.Set(cache, "_components", components);
        var map = Activator.CreateInstance(native.Type(assembly, assembly + ".TypeIndexMap"))!;
        var indexes = (System.Collections.IDictionary)map.GetType().GetField("_typeIndex", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(map)!;
        indexes.Add(entityType, 0);
        NativePartialYieldFixture.Set(cache, "_typeIndexMap", map);
        native.YielderType.BaseType!.GetField("_componentCache", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(native.Yielder, cache);

        const BindingFlags methods = BindingFlags.Static | BindingFlags.NonPublic;
        var capture = provider.GetMethod("CaptureNamedYield", methods)!;
        var role = Enum.Parse(capture.GetParameters()[1].ParameterType, "Unclassified");
        var saved = Array.CreateInstance(capture.ReturnType, 1);
        saved.SetValue(capture.Invoke(null, [native.Yielder, role, false]), 0);
        var yielders = Array.CreateInstance(native.YielderType, 1);
        yielders.SetValue(native.Yielder, 0);
        var compare = provider.GetMethod("MatchYielders", methods)!;
        bool Matches() => (bool)compare.Invoke(null, [entity, saved, yielders, null, null])!;

        Assert.True(Matches());
        native.Decrease(1);
        Assert.False(Matches());
        native.YielderType.GetMethod("ResetYield")!.Invoke(native.Yielder, null);
        Assert.True(Matches());
        native.EnabledField.SetValue(native.Yielder, false);
        Assert.False(Matches());
        native.EnabledField.SetValue(native.Yielder, true);
        components[0] = RuntimeHelpers.GetUninitializedObject(entityType);
        Assert.False(Matches());
    }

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
