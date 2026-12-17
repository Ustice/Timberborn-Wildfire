using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

internal sealed class NativePartialYieldFixture : IDisposable
{
    private readonly NativeManagedTestContext _native = new();
    internal readonly Type YielderType, AmountType, Helper;
    internal readonly FieldInfo EnabledField;
    internal readonly object Yielder, Reservable;
    internal object LastNativeLoader = null!, LastNativeSaver = null!;
    private readonly string _family;
    internal NativePartialYieldFixture(string family = "Gatherable")
    {
        Helper = _native.LoadMod().GetType("Wildfire.Timberborn.Compatibility.TimberbornPartialYieldLoss")!;
        YielderType = Type("Timberborn.Yielding", "Timberborn.Yielding.Yielder");
        AmountType = Type("Timberborn.Goods", "Timberborn.Goods.GoodAmount");
        EnabledField = YielderType.BaseType!.GetField("<Enabled>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!;
        _family = family;
        Yielder = NewYielder(family);
        Reservable = YielderType.GetProperty("Reservable")!.GetValue(Yielder)!;
    }
    // Unity ships a different JToken.WriteTo overload than the xUnit host.
    internal void UseGameJson() => _native.LoadNative("Newtonsoft.Json");
    internal object GroupOwner(object entity) => ModType("Wildfire.Timberborn.Runtime.NativeComponentOwner")
        .GetMethod("Group", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [entity])!;
    internal Type ModType(string name) => _native.LoadMod().GetType(name)!;
    internal Type Type(string assembly, string name) => _native.LoadNative(assembly).GetType(name)!;
    internal void InitializePlantYield(object yielder, object spec, string good, int count)
    {
        var initialize = YielderType.GetMethod("Initialize")!;
        var amount = Activator.CreateInstance(AmountType, good, count);
        // GatherableSpec and CuttableSpec both return false on Timberborn 1.1.2.9.
        if (initialize.GetParameters() is [_, { Name: "persistYield" }, _, _, _])
            initialize.Invoke(yielder, [spec, false, amount, null, "Gather"]);
        else
            initialize.Invoke(yielder, [spec, amount, null, "Gather"]);
    }

    internal object NewYielder(string name = "Gatherable", string good = "Carrot", int capacity = 5)
    {
        var yielder = RuntimeHelpers.GetUninitializedObject(YielderType);
        var amountSpecType = Type("Timberborn.Goods", "Timberborn.Goods.GoodAmountSpec");
        var amountSpec = Activator.CreateInstance(amountSpecType)!;
        amountSpecType.GetProperty("Id")!.SetValue(amountSpec, good);
        amountSpecType.GetProperty("Amount")!.SetValue(amountSpec, capacity);
        var specType = Type("Timberborn.Yielding", "Timberborn.Yielding.YielderSpec");
        var spec = Activator.CreateInstance(specType)!;
        specType.GetProperty("YielderComponentName")!.SetValue(spec, name);
        specType.GetProperty("Yield")!.SetValue(spec, amountSpec);
        InitializePlantYield(yielder, spec, good, capacity);
        Set(yielder, "<Reservable>k__BackingField", Activator.CreateInstance(Type("Timberborn.ReservableSystem", "Timberborn.ReservableSystem.Reservable"))!);
        EnabledField.SetValue(yielder, true);
        return yielder;
    }
    internal object Apply(int requested, string name = "Gatherable", string good = "Carrot") => Helper
        .GetMethod("Apply", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [Yielder, name, good, requested])!;
    internal string Status(object value) => value.GetType().GetProperty("Status")!.GetValue(value)!.ToString()!;
    internal int Removed(object value) => (int)value.GetType().GetProperty("Removed")!.GetValue(value)!;
    internal int Current => Quantity(Yielder);
    internal int Initial => InitialQuantity(Yielder);
    internal int Quantity(object yielder) => AmountQuantity(YielderType.GetProperty("Yield")!.GetValue(yielder)!);
    internal int RawQuantity(object yielder) => AmountQuantity(Get(yielder, "_yield"));
    internal int InitialQuantity(object yielder) => AmountQuantity(Get(yielder, "_initialYield"));
    internal int AmountQuantity(object amount) => (int)AmountType.GetProperty("Amount")!.GetValue(amount)!;
    internal bool HasPersistenceFlag => YielderType.GetField("_persistYield", BindingFlags.Instance | BindingFlags.NonPublic) != null;
    internal void Decrease(int amount) => YielderType.GetMethod("DecreaseYield")!.Invoke(Yielder,
        [Activator.CreateInstance(AmountType, "Carrot", amount)]);
    internal object Correction(object yielder)
    {
        var family = (string)YielderType.GetProperty("ComponentName")!.GetValue(yielder)!;
        string assembly = family == "Gatherable" ? "Timberborn.Gathering" : "Timberborn.Cutting";
        string field = "_" + family.ToLowerInvariant();
        var specType = Type(assembly, $"{assembly}.{family}Spec");
        var spec = Activator.CreateInstance(specType)!;
        specType.GetProperty("Yielder")!.SetValue(spec, YielderType.GetProperty("YielderSpec")!.GetValue(yielder));
        var plant = RuntimeHelpers.GetUninitializedObject(Type(assembly, $"{assembly}.{family}"));
        Set(plant, field + "Spec", spec);
        Set(plant, "<Yielder>k__BackingField", yielder);
        var correction = Activator.CreateInstance(ModType($"Wildfire.Timberborn.Compatibility.Timberborn{family}YieldLoadCorrection"))!;
        Set(correction, field, plant);
        return correction;
    }

    internal void Restore(object loaded)
    {
        var correction = Correction(loaded);
        correction.GetType().GetMethod("Load")!.Invoke(correction, [LastNativeLoader]);
        correction.GetType().GetMethod("PreInitializeEntity")!.Invoke(correction, null);
    }

    internal object SaveLoadNative() => SaveLoad(false);
    internal object GoodService(string good = "Carrot")
    {
        var goodSpecType = Type("Timberborn.Goods", "Timberborn.Goods.GoodSpec");
        var spec = Activator.CreateInstance(goodSpecType)!;
        goodSpecType.GetProperty("Id")!.SetValue(spec, good);
        var service = RuntimeHelpers.GetUninitializedObject(Type("Timberborn.Goods", "Timberborn.Goods.GoodService"));
        var dictionary = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), goodSpecType))!;
        dictionary.Add(good, spec);
        Set(service, "_goodSpecsById", dictionary);
        return service;
    }

    internal object AmountSerializer(string good)
    {
        var service = GoodService(good);
        var goodSerializer = Activator.CreateInstance(Type("Timberborn.Goods", "Timberborn.Goods.SerializedGoodValueSerializer"), service)!;
        return Activator.CreateInstance(Type("Timberborn.Goods", "Timberborn.Goods.GoodAmountSerializer"), goodSerializer)!;
    }

    internal object SaveLoad(bool corrected = true, bool nativePersistence = false)
    {
        var amountSerializer = AmountSerializer("Carrot");
        Set(Yielder, "_goodAmountSerializer", amountSerializer);
        var serialized = Activator.CreateInstance(Type("Timberborn.WorldSerialization", "Timberborn.WorldSerialization.SerializedEntity"),
            Guid.NewGuid(), "Fixture.Crop")!;
        var saver = Activator.CreateInstance(Type("Timberborn.WorldPersistence", "Timberborn.WorldPersistence.EntitySaver"), serialized)!;
        LastNativeSaver = saver;
        if (nativePersistence && HasPersistenceFlag) Set(Yielder, "_persistYield", true);
        YielderType.GetMethod("Save")!.Invoke(Yielder, [saver]);
        if (corrected)
        {
            var correction = Correction(Yielder);
            correction.GetType().GetMethod("Save")!.Invoke(correction, [saver]);
        }
        var loaded = NewYielder(_family);
        if (nativePersistence && HasPersistenceFlag) Set(loaded, "_persistYield", true);
        Set(loaded, "_goodAmountSerializer", amountSerializer);
        var loader = Activator.CreateInstance(Type("Timberborn.WorldPersistence", "Timberborn.WorldPersistence.EntityLoader"), serialized)!;
        LastNativeLoader = loader;
        YielderType.GetMethod("Load")!.Invoke(loaded, [loader]);
        if (corrected) Restore(loaded);
        return loaded;
    }
    internal static object Get(object target, string field) => target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    internal static void Set(object target, string field, object value) => target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);
    public void Dispose() => _native.Dispose();
}
