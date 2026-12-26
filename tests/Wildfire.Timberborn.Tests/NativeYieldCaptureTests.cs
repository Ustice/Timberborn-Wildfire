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
        var (cache, components) = Cache(native, entity);
        Bind(native, entity, cache);
        Bind(native, native.Yielder, cache);
        const BindingFlags methods = BindingFlags.Static | BindingFlags.NonPublic;
        var capture = provider.GetMethod("CaptureNamedYield", methods)!;
        var role = Enum.Parse(capture.GetParameters()[1].ParameterType, "Unclassified");
        var saved = Array.CreateInstance(capture.ReturnType, 1);
        saved.SetValue(capture.Invoke(null, [native.Yielder, role, false]), 0);
        var yielders = Array.CreateInstance(native.YielderType, 1);
        yielders.SetValue(native.Yielder, 0);
        var compare = provider.GetMethod("MatchYielders", methods)!;
        var owner = Activator.CreateInstance(compare.GetParameters()[0].ParameterType,
            BindingFlags.NonPublic | BindingFlags.Instance, null, [entity], null)!;
        var worker = owner.GetType().GetMethod("SharedCacheOnly", methods)!.Invoke(null, [entity])!;
        bool supported = owner.GetType().GetField("Cache", methods)!.GetValue(null) is not null;
        bool Matches(object reader) => (bool)compare.Invoke(null, [reader, saved, yielders, null, null])!;
        void Check(bool expected)
        {
            Assert.Equal(expected, Matches(owner));
            Assert.Equal(supported && expected, Matches(worker));
        }

        Check(true);
        native.Decrease(1);
        Check(false);
        native.YielderType.GetMethod("ResetYield")!.Invoke(native.Yielder, null);
        Check(true);
        native.EnabledField.SetValue(native.Yielder, false);
        Check(false);
        native.EnabledField.SetValue(native.Yielder, true);

        // A new cache resolving to the same entity is valid only after a serial read.
        Bind(native, native.Yielder, Cache(native, entity).Cache);
        Assert.False(Matches(worker));
        Assert.True(Matches(owner));
        Bind(native, native.Yielder, cache);
        components[0] = RuntimeHelpers.GetUninitializedObject(entityType);
        Assert.False(Matches(owner));
    }

    [Fact]
    public void RetainedAndFreshReadsRejectAReboundSecondYielder()
    {
        using var native = new NativePartialYieldFixture("Cuttable");
        var entityType = native.Type("Timberborn.EntitySystem", "Timberborn.EntitySystem.EntityComponent");
        var entity = RuntimeHelpers.GetUninitializedObject(entityType);
        var cache = Cache(native, entity).Cache;
        var second = native.NewYielder("Gatherable");
        Bind(native, entity, cache);
        Bind(native, native.Yielder, cache);
        Bind(native, second, cache);

        var retained = Array.CreateInstance(native.YielderType, 2);
        retained.SetValue(native.Yielder, 0);
        retained.SetValue(second, 1);
        var fresh = Activator.CreateInstance(typeof(List<>).MakeGenericType(native.YielderType), [retained])!;
        var provider = native.ModType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider");
        var compare = provider.GetMethod("SameYieldOwners", BindingFlags.Static | BindingFlags.NonPublic)!;
        void Check(bool expected)
        {
            var owner = native.GroupOwner(entity);
            Assert.Equal(expected, (bool)compare.Invoke(null, [owner, retained])!);
            Assert.Equal(expected, (bool)compare.Invoke(null, [owner, fresh])!);
        }

        Check(true);
        Bind(native, second, Cache(native, RuntimeHelpers.GetUninitializedObject(entityType)).Cache);
        Check(false);
        Bind(native, second, cache);
        Check(true);
    }

    [Theory]
    [InlineData("Cuttable", "_cuttable")]
    [InlineData("Gatherable", "_gatherable")]
    public void ManagedPlantReadChecksLiveAmountAndRoleWithoutAUnityOwner(string family, string field)
    {
        using var native = new NativePartialYieldFixture(family);
        var provider = native.ModType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider");
        const BindingFlags methods = BindingFlags.Static | BindingFlags.NonPublic;
        var capture = provider.GetMethod("CaptureNamedYield", methods)!;
        var role = Enum.Parse(capture.GetParameters()[1].ParameterType, family);
        var saved = Array.CreateInstance(capture.ReturnType, 1);
        saved.SetValue(capture.Invoke(null, [native.Yielder, role, false]), 0);
        var named = Array.CreateInstance(native.YielderType, 1);
        named.SetValue(native.Yielder, 0);
        var correction = native.Correction(native.Yielder);
        var plant = correction.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(correction)!;
        var compare = provider.GetMethod("SameYieldValues", methods)!;
        // No component cache is installed. Component lookup here would fail.
        bool Matches() => (bool)compare.Invoke(null, [saved, named,
            family == "Cuttable" ? plant : null, family == "Gatherable" ? plant : null])!;

        Assert.True(Matches());
        native.Decrease(1);
        Assert.False(Matches());
        native.YielderType.GetMethod("ResetYield")!.Invoke(native.Yielder, null);
        Assert.True(Matches());
        plant.GetType().GetProperty("Yielder")!.SetValue(plant, native.NewYielder(family));
        Assert.False(Matches());
    }

    [Fact]
    public void PlantOwnershipChecksReboundComponentsAndExpiresAfterTheRead()
    {
        using var native = new NativePartialYieldFixture("Cuttable");
        var entityType = native.Type("Timberborn.EntitySystem", "Timberborn.EntitySystem.EntityComponent");
        var entity = RuntimeHelpers.GetUninitializedObject(entityType);
        var other = RuntimeHelpers.GetUninitializedObject(entityType);
        var (cache, components) = Cache(native, entity);
        Bind(native, entity, cache);
        Bind(native, native.Yielder, cache);

        var current = native.GroupOwner(entity);
        var owns = current.GetType().GetMethod("Owns", BindingFlags.NonPublic | BindingFlags.Instance)!;
        bool Matches(object owner) => (bool)owns.Invoke(owner, [native.Yielder])!;

        var ownerType = current.GetType();
        var worker = ownerType.GetMethod("SharedCacheOnly", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [entity])!;
        // The private reader is absent on unreviewed builds. A worker must
        // decline even a valid link there, leaving it to the serial check.
        var canRead = ownerType.GetField("Cache", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null) is not null;
        Assert.Equal(canRead, Matches(worker));
        Assert.True(Matches(current));
        Bind(native, native.Yielder, Cache(native, other).Cache);
        Assert.False(Matches(worker));
        Assert.False(Matches(current));
        // Same resolved entity, different cache. Only the serial reader
        // may follow the link, since resolving it may change native state.
        Bind(native, native.Yielder, Cache(native, entity).Cache);
        Assert.False(Matches(worker));
        Assert.True(Matches(current));

        Bind(native, native.Yielder, cache);
        components[0] = other;
        Assert.False(Matches(native.GroupOwner(entity)));
    }

    [Fact]
    public void PlantAdmissionRequiresTheOriginalCacheOnBothComponents()
    {
        using var native = new NativePartialYieldFixture("Cuttable");
        var entity = RuntimeHelpers.GetUninitializedObject(native.Type("Timberborn.EntitySystem", "Timberborn.EntitySystem.EntityComponent"));
        var block = RuntimeHelpers.GetUninitializedObject(native.Type("Timberborn.BlockSystem", "Timberborn.BlockSystem.BlockObject"));
        var first = Cache(native, entity).Cache;
        var next = Cache(native, entity).Cache;
        Bind(native, entity, first);
        Bind(native, block, first);

        var type = native.ModType("Wildfire.Timberborn.Runtime.NativeComponentOwner");
        const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
        var capture = type.GetMethod("AtAdmission", statics)!;
        var owns = type.GetMethod("Owns", BindingFlags.Instance | BindingFlags.NonPublic)!;
        bool Bound(object stamp, object component) => (bool)owns.Invoke(stamp, [component])!;
        bool supported = type.GetField("Cache", statics)!.GetValue(null) is not null;
        var admitted = capture.Invoke(null, [entity, block])!;
        Assert.Equal(supported, Bound(admitted, entity));
        Assert.Equal(supported, Bound(admitted, block));

        Bind(native, block, next);
        Assert.False(Bound(admitted, block));
        var split = capture.Invoke(null, [entity, block])!;
        Assert.False(Bound(split, entity));
        Assert.False(Bound(split, block));

        // Even rebinding both to a single new cache needs fresh admission.
        Bind(native, entity, next);
        Assert.False(Bound(admitted, entity));
        Assert.False(Bound(admitted, block));
        Assert.Equal(supported, Bound(capture.Invoke(null, [entity, block])!, entity));
    }

    private static void Bind(NativePartialYieldFixture native, object component, object cache) =>
        native.YielderType.BaseType!.GetField("_componentCache", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(component, cache);

    private static (object Cache, List<object> Components) Cache(NativePartialYieldFixture native, object entity)
    {
        const string assembly = "Timberborn.BaseComponentSystem";
        var cache = RuntimeHelpers.GetUninitializedObject(native.Type(assembly, assembly + ".ComponentCache"));
        var components = new List<object> { entity, native.Yielder };
        NativePartialYieldFixture.Set(cache, "_components", components);
        var map = Activator.CreateInstance(native.Type(assembly, assembly + ".TypeIndexMap"))!;
        var indexes = (System.Collections.IDictionary)map.GetType().GetField("_typeIndex", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(map)!;
        indexes.Add(entity.GetType(), 0);
        NativePartialYieldFixture.Set(cache, "_typeIndexMap", map);
        return (cache, components);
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
        int notifications = 0;
        EventHandler count = (_, _) => notifications++;
        native.YielderType.GetEvent("YieldAdded")!.AddEventHandler(native.Yielder, count);
        native.YielderType.GetEvent("YieldDecreased")!.AddEventHandler(native.Yielder, count);
        // The next debit raises a notification. Check the silent interval first.
        native.YielderType.GetMethod("RemoveRemainingYield")!.Invoke(native.Yielder, null);
        Assert.Equal(0, notifications);
        Assert.False(Matches(ripe));
        var empty = Read();
        native.Decrease(1);
        Assert.Equal(1, notifications);
        Assert.Equal(-1, native.Current);
        Assert.True(Matches(empty));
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
