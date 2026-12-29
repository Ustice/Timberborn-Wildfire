using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeYieldCaptureTests
{
    private const BindingFlags Methods = BindingFlags.Static | BindingFlags.NonPublic;

    private static (MethodInfo Compare, Array Saved, Array Named) CaptureYielders(
        NativePartialYieldFixture native, params (object Yielder, string Role)[] readings)
    {
        var provider = native.ModType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider");
        var capture = provider.GetMethod("CaptureNamedYield", Methods)!;
        var roleType = capture.GetParameters()[1].ParameterType;
        var saved = Array.CreateInstance(capture.ReturnType, readings.Length);
        var named = Array.CreateInstance(native.YielderType, readings.Length);
        for (int i = 0; i < readings.Length; i++)
        {
            var (yielder, role) = readings[i];
            named.SetValue(yielder, i);
            saved.SetValue(capture.Invoke(null, [yielder, Enum.Parse(roleType, role), false]), i);
        }
        return (provider.GetMethod("MatchYielders", Methods)!, saved, named);
    }

    [Fact]
    public void ManagedBushRequiresTheCurrentGatherableSpecAndLifecycleOwner()
    {
        using var native = new NativePartialYieldFixture();
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        Type Game(string family, string type) => native.Type($"Timberborn.{family}", $"Timberborn.{family}.{type}");
        var entity = RuntimeHelpers.GetUninitializedObject(Game("EntitySystem", "EntityComponent"));
        var block = RuntimeHelpers.GetUninitializedObject(Game("BlockSystem", "BlockObject"));
        var life = RuntimeHelpers.GetUninitializedObject(Game("NaturalResourcesLifecycle", "LivingNaturalResource"));
        var growth = RuntimeHelpers.GetUninitializedObject(Game("Growing", "Growable"));
        var gather = NativePartialYieldFixture.Get(native.Correction(native.Yielder), "_gatherable");
        var template = Activator.CreateInstance(Game("TemplateSystem", "TemplateSpec"))!;
        template.GetType().GetProperty("TemplateName")!.SetValue(template, "BlueberryBush");
        var (cache, components) = Cache(native, entity);
        components.AddRange([block, gather, template, life, growth]);
        var map = NativePartialYieldFixture.Get(cache, "_typeIndexMap");
        var indices = (System.Collections.IDictionary)NativePartialYieldFixture.Get(map, "_typeIndex");
        foreach (var type in new[] { Game("GoodStackSystem", "GoodStack"), Game("Cutting", "Cuttable"),
            native.ModType("Wildfire.Timberborn.FireBell.NaturalWaterIntakeSpec") }) indices[type] = null;
        for (int i = 0; i < components.Count; i++)
        {
            var component = components[i];
            indices[component.GetType()] = i;
            if (component != template) Bind(native, component, cache);
        }

        var (plant, check, supported) = CaptureBush(native, entity, block);

        // No native lookup is permitted on the worker. Replacing a decorator
        // or rebinding a component must still invalidate a matched quantity.
        NativePartialYieldFixture.Set(cache, "_typeIndexMap", null!);
        bool Matches() => (bool)plant.GetType().GetMethod("MatchesManaged", instance)!.Invoke(plant, [check])!;
        Assert.Equal(supported, Matches());
        var decorator = NativePartialYieldFixture.Get(gather, "_gatherableSpec");
        var declared = decorator.GetType().GetProperty("Yielder")!;
        var original = declared.GetValue(decorator);
        declared.SetValue(decorator, null);
        Assert.False(Matches());
        declared.SetValue(decorator, original);
        foreach (var component in new[] { gather, growth, life })
        {
            Bind(native, component, Cache(native, entity).Cache);
            Assert.False(Matches());
            Bind(native, component, cache);
            Assert.Equal(supported, Matches());
        }
    }

    private static (object Plant, object Check, bool Supported) CaptureBush(
        NativePartialYieldFixture native, object entity, object block)
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        Type Mapping(string type) => native.ModType($"Wildfire.Timberborn.Mapping.{type}");
        var (compare, saved, _) = CaptureYielders(native, (native.Yielder, "Gatherable"));
        var provider = compare.DeclaringType!;
        var id = Guid.NewGuid();
        var shape = Enum.Parse(Mapping("TimberbornInitialBodyShape"), "Vegetation");
        var slot = Mapping("TimberbornMaterialFootprintSlot");
        var cell = Activator.CreateInstance(Mapping("TimberbornCellCoordinates"), 0, 0, 0);
        var footprint = Array.CreateInstance(slot, 1);
        footprint.SetValue(Activator.CreateInstance(slot, cell, 1), 0);
        var body = Activator.CreateInstance(Mapping("TimberbornInitialMaterialBody"), id, "BlueberryBush", shape,
            footprint, saved, Array.CreateInstance(Mapping("TimberbornInventoryMaterial"), 0), null);
        var empty = Array.CreateInstance(native.ModType("Wildfire.Timberborn.Runtime.TimberbornDeclaredInventory"), 0);
        Type Nested(string name) => provider.GetNestedType(name, BindingFlags.NonPublic)!;
        var plant = Nested("PlantBindings").GetMethod("Observe", Methods)!.Invoke(null, [entity, body, empty])!;
        var facts = Activator.CreateInstance(Nested("CapturedNativeBody"), null, body, null, empty, null, plant, null)!;
        var identity = Activator.CreateInstance(Nested("BlockIdentity"), entity, block, id, null, null);
        var check = Activator.CreateInstance(Nested("BodyCheck"), identity, facts, false, true)!;
        Assert.Equal("Plant", check.GetType().GetProperty("Candidate", instance)!.GetValue(check)!.ToString());
        return (plant, check, compare.GetParameters()[0].ParameterType.GetField("Cache", Methods)!.GetValue(null) is not null);
    }

    [Fact]
    public void ScavengingAndRebindingInvalidateTheRetainedRuinYield()
    {
        using var native = new NativePartialYieldFixture("Ruin");
        var entityType = native.Type("Timberborn.EntitySystem", "Timberborn.EntitySystem.EntityComponent");
        var entity = RuntimeHelpers.GetUninitializedObject(entityType);
        var (cache, components) = Cache(native, entity);
        Bind(native, entity, cache);
        Bind(native, native.Yielder, cache);
        var (compare, saved, yielders) = CaptureYielders(native, (native.Yielder, "Unclassified"));
        var owner = Activator.CreateInstance(compare.GetParameters()[0].ParameterType,
            BindingFlags.NonPublic | BindingFlags.Instance, null, [entity], null)!;
        var worker = owner.GetType().GetMethod("SharedCacheOnly", Methods)!.Invoke(null, [entity])!;
        bool supported = owner.GetType().GetField("Cache", Methods)!.GetValue(null) is not null;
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
    public void RetainedAndFreshReadsValidateEveryYielderAndItsOwner()
    {
        using var native = new NativePartialYieldFixture("Cuttable");
        var entityType = native.Type("Timberborn.EntitySystem", "Timberborn.EntitySystem.EntityComponent");
        var entity = RuntimeHelpers.GetUninitializedObject(entityType);
        var cache = Cache(native, entity).Cache;
        var second = native.NewYielder("Gatherable");
        Bind(native, entity, cache);
        Bind(native, native.Yielder, cache);
        Bind(native, second, cache);

        var (compare, saved, retained) = CaptureYielders(native,
            (native.Yielder, "Cuttable"), (second, "Gatherable"));
        var fresh = Activator.CreateInstance(typeof(List<>).MakeGenericType(native.YielderType), [retained])!;
        var cut = NativePartialYieldFixture.Get(native.Correction(native.Yielder), "_cuttable");
        var gather = NativePartialYieldFixture.Get(native.Correction(second), "_gatherable");
        void Check(bool expected)
        {
            var owner = native.GroupOwner(entity);
            bool Matches(object named) => (bool)compare.Invoke(null, [owner, saved, named, cut, gather])!;
            Assert.Equal(expected, Matches(retained));
            Assert.Equal(expected, Matches(fresh));
        }

        Check(true);
        native.EnabledField.SetValue(second, false);
        Check(false);
        native.EnabledField.SetValue(second, true);
        Check(true);
        Bind(native, second, Cache(native, RuntimeHelpers.GetUninitializedObject(entityType)).Cache);
        Check(false);
        Bind(native, second, cache);
        Check(true);
        gather.GetType().GetProperty("Yielder")!.SetValue(gather, native.Yielder);
        Check(false);
    }

    [Theory]
    [InlineData("Cuttable", "_cuttable")]
    [InlineData("Gatherable", "_gatherable")]
    public void ManagedPlantReadChecksLiveAmountAndRoleWithoutResolvingComponents(string family, string field)
    {
        using var native = new NativePartialYieldFixture(family);
        var entityType = native.Type("Timberborn.EntitySystem", "Timberborn.EntitySystem.EntityComponent");
        var entity = RuntimeHelpers.GetUninitializedObject(entityType);
        var cache = Cache(native, entity).Cache;
        Bind(native, entity, cache);
        Bind(native, native.Yielder, cache);
        var (compare, saved, named) = CaptureYielders(native, (native.Yielder, family));
        var plant = NativePartialYieldFixture.Get(native.Correction(native.Yielder), field);
        var ownerType = compare.GetParameters()[0].ParameterType;
        var worker = ownerType.GetMethod("SharedCacheOnly", Methods)!.Invoke(null, [entity])!;
        bool Matches() => (bool)compare.Invoke(null, [worker, saved, named,
            family == "Cuttable" ? plant : null, family == "Gatherable" ? plant : null])!;

        // Cache identity is available, but any attempt to resolve a component would fail.
        NativePartialYieldFixture.Set(cache, "_typeIndexMap", null!);
        if (ownerType.GetField("Cache", Methods)!.GetValue(null) is null)
        {
            Assert.False(Matches());
            return;
        }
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
        // Rebinding the entity cannot restore the yielder's discarded proof.
        Bind(native, entity, Cache(native, entity).Cache);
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
