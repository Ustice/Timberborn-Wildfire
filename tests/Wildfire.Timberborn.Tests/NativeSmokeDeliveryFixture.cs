using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

// Executes native managed bonuses and status events on supplied component caches.
// No Unity GameObject truth, animation, status rendering, or complete beaver lifecycle is modeled.
internal sealed class NativeSmokeDeliveryFixture
{
    private static readonly NativeManagedTestContext Native = NativeManagedTestContext.ProxyContracts;
    internal const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    internal readonly object Registry, Adapter, Actuator, Dispatcher;
    internal readonly object Events = Activator.CreateInstance(T("Timberborn.SingletonSystem", "EventBus"))!;
    private readonly object _loc;
    internal readonly Dictionary<string, object> Coughs = new();
    internal readonly Dictionary<string, object> Workers = new();
    internal readonly Dictionary<string, object> Characters = new();
    internal Action<string>? OnLog;
    internal const string A = "00000000-0000-0000-0000-000000000001";
    internal const string B = "00000000-0000-0000-0000-000000000002";

    internal NativeSmokeDeliveryFixture()
    {
        Registry = Activator.CreateInstance(T("Timberborn.EntitySystem", "EntityRegistry"))!;
        _loc = NativePersistenceProxy.Create(T("Timberborn.Localization", "ILoc"), (_, args) => args[0]);
        var log = Proxy("Runtime.ITimberbornFireLogSink", (_, args) => { OnLog?.Invoke((string)args[0]!); return null; });
        Adapter = New("Beavers.TimberbornEntityRegistryBeaverWorkerSpeedAdapter", Registry, _loc, log);
        Actuator = New("Beavers.TimberbornWorkerSpeedBeaverFieldBehaviorActuator", Adapter);
        var options = Record("Beavers.TimberbornBeaverFieldBehaviorOptions", new() { ["SmokeCoughingThresholdSamples"] = 1 });
        Dispatcher = New("Beavers.TimberbornBeaverFieldBehaviorDispatcher", Actuator, log, options);
    }

    internal object CreateResidents()
    {
        object Unused(string name) => Proxy(name, (method, _) => throw new InvalidOperationException(method.Name));
        return CreateResidents(Unused("Beavers.ITimberbornBeaverPositionProvider"),
            Unused("Visuals.ITimberbornGpuVisualFieldSurface"), Unused("Runtime.ITimberbornFireLogSink"));
    }

    internal object CreateResidents(object positions, object surface, object log)
    {
        var residents = New("Beavers.ResidentExposure", Registry, positions, surface, _loc, log, Events);
        // Preserve the fixture's native status toggles and single-sample threshold.
        Set(residents, "_reactions", Adapter);
        Set(residents, "_behavior", Dispatcher);
        return residents;
    }

    internal void Add(string id, bool status = true, bool worker = false)
    {
        var entity = Blank(T("Timberborn.EntitySystem", "EntityComponent"));
        Set(entity, "<EntityId>k__BackingField", Guid.Parse(id));
        var character = Blank(T("Timberborn.Characters", "Character"));
        Set(character, "<Alive>k__BackingField", true);
        Characters.Add(id, character);
        List<object> components = [entity, Blank(T("Timberborn.Beavers", "Beaver")), character];
        if (worker)
        {
            var nativeWorker = Blank(T("Timberborn.WorkSystem", "Worker"));
            Set(nativeWorker, "_workingSpeedMultiplier", 1f);
            var manager = Blank(T("Timberborn.BonusSystem", "BonusManager"));
            var bonusType = manager.GetType().GetNestedType("Bonus", BindingFlags.NonPublic)!;
            var bonuses = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), bonusType))!;
            bonuses.Add("WorkingSpeed", Activator.CreateInstance(bonusType, 1f, .05f, 1000f));
            Set(manager, "_bonuses", bonuses);
            Set(nativeWorker, "_bonusManager", manager);
            components.Add(manager);
            components.Add(nativeWorker); Workers.Add(id, nativeWorker);
        }
        if (status)
        {
            components.Add(Blank(T("Timberborn.StatusSystem", "StatusSubject")));
            var cough = Blank(T("Timberborn.StatusSystem", "StatusToggle"));
            var choke = Blank(T("Timberborn.StatusSystem", "StatusToggle"));
            Coughs.Add(id, cough);
            Type toggles = Adapter.GetType().GetNestedType("TimberbornBeaverSmokeStatusToggles", BindingFlags.NonPublic)!;
            var pair = Activator.CreateInstance(toggles, Flags, null, [cough, choke], null)!;
            ((IDictionary)GetField(Adapter, "_statusTogglesByBeaverId")!).Add(id, pair);
        }
        Bind(components);
        ((IDictionary)GetField(Registry, "_entities")!).Add(Guid.Parse(id), entity);
    }

    internal void OnToggle(string id, Action action)
    {
        EventHandler<EventArgs> handler = (_, _) => action();
        Coughs[id].GetType().GetEvent("StatusToggled")!.AddEventHandler(Coughs[id], handler);
    }
    internal bool Active(string id) => (bool)Get(Coughs[id], "IsActive")!;
    internal object Bonuses(string id) => GetField(Workers[id], "_bonusManager")!;
    internal void AddSpeed(string id, float delta) => Call(Bonuses(id), "AddBonus", "WorkingSpeed", delta);
    internal float Speed(string id) => (float)Call(Bonuses(id), "Multiplier", "WorkingSpeed")!;
    internal void OnBonus(string id, Action action)
    {
        var owner = Bonuses(id);
        var changed = owner.GetType().GetEvent("BonusValueChanged")!;
        var type = changed.EventHandlerType!;
        var arguments = type.GetMethod("Invoke")!.GetParameters().Select(p =>
            System.Linq.Expressions.Expression.Parameter(p.ParameterType)).ToArray();
        var invoke = System.Linq.Expressions.Expression.Invoke(System.Linq.Expressions.Expression.Constant(action));
        changed.AddEventHandler(owner, System.Linq.Expressions.Expression.Lambda(type, invoke, arguments).Compile());
    }
    internal void Dispatch(uint tick, bool exposed, params string[] ids) => Call(Dispatcher, "Dispatch", Snapshot(exposed, ids), tick);
    internal object Snapshot(bool exposed, params string[] ids)
    {
        Array values = Array.CreateInstance(M("Beavers.TimberbornBeaverFieldExposureClassification"), ids.Length);
        for (int i = 0; i < ids.Length; i++) values.SetValue(Record("Beavers.TimberbornBeaverFieldExposureClassification",
            new() { ["BeaverId"] = ids[i], ["RespiratoryExposureCells"] = exposed ? 1 : 0 }), i);
        return M("Beavers.TimberbornBeaverFieldExposureSnapshot").GetMethod("FromClassifications")!.Invoke(null, [ids.Length, 0, 0, values])!;
    }
    internal object[] History() => ((IEnumerable)Get(Call(Dispatcher, "CaptureState")!, "Entries")!).Cast<object>().ToArray();

    // Write the companion fields through Timberborn's own singleton serializer.
    // Each save uses a fresh object so clearing the last penalty drops the key.
    internal static object SavedEffects(object residents, bool ready = true)
    {
        object NewGameType(string assembly, string name, params object[] args) =>
            Activator.CreateInstance(T(assembly, name), args)!;
        var version = T("Timberborn.Versioning", "Version").GetMethod("Create")!.Invoke(null, ["1.0.0.0"])!;
        var world = NewGameType("Timberborn.WorldSerialization", "SerializedWorld", version);
        var saver = NewGameType("Timberborn.WorldPersistence", "SingletonSaver", world);
        var key = NewGameType("Timberborn.WorldPersistence", "SingletonKey", "WildfireRuntime");
        var state = NativeInjuryFixture.Call(saver, "GetSingleton", key)!;
        Call(residents, "SaveEffects", state, ready);
        var saved = NativeInjuryFixture.Call(world, "GetSingleton", "WildfireRuntime")!;
        return NewGameType("Timberborn.Persistence", "ObjectLoader", saved);
    }

    internal void RestoreFrom(NativeSmokeDeliveryFixture before)
    {
        var residents = CreateResidents();
        Call(residents, "LoadEffects", SavedEffects(before.CreateResidents()));
        Call(residents, "RestoreSmoke", before.RoundTripSmoke());
    }

    // The adapter and its state types live in the native proxy load context.
    // Round-trip just this resident history through that assembly's save codec.
    internal object RoundTripSmoke()
    {
        const string envelope = "Persistence.TimberbornWildfirePersistenceSnapshot";
        var empty = M(envelope).GetField("Empty")!.GetValue(null)!;
        var snapshot = New(envelope, Get(empty, "PersistenceVersion"), null, Get(empty, "AshField"),
            Call(Dispatcher, "CaptureState"), Get(empty, "Consequences"), null);
        var codec = M("Persistence.TimberbornWildfirePersistenceCodec");
        var text = codec.GetMethod("Encode")!.Invoke(null, [snapshot]);
        return Get(codec.GetMethod("Decode")!.Invoke(null, [text])!, "BeaverBehavior")!;
    }

    internal static Type T(string assembly, string name) => Native.LoadNative(assembly).GetType(assembly + "." + name)!;
    internal static Type M(string name) => Native.LoadMod().GetType("Wildfire.Timberborn." + name)!;
    internal static object New(string name, params object?[] args) => Activator.CreateInstance(M(name), args)!;
    internal static object Blank(Type type) => RuntimeHelpers.GetUninitializedObject(type);
    internal static object? Get(object value, string property) => value.GetType().GetProperty(property)!.GetValue(value);
    internal static object? GetField(object value, string field) => value.GetType().GetField(field, Flags)!.GetValue(value);
    internal static void Set(object value, string field, object? data) => value.GetType().GetField(field, Flags)!.SetValue(value, data);
    internal static object? Call(object value, string method, params object?[] args) => value.GetType().GetMethod(method, Flags)!.Invoke(value, args);
    internal static object Proxy(string name, Func<MethodInfo, object?[], object?> call) => NativePersistenceProxy.Create(M(name), call);
    internal static object Record(string name, Dictionary<string, object?> values)
    {
        var constructor = M(name).GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        return constructor.Invoke(constructor.GetParameters().Select(p => values.TryGetValue(p.Name!, out var value) ? value :
            p.HasDefaultValue ? p.DefaultValue : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null).ToArray());
    }
    private static void Bind(List<object> components)
    {
        var cache = Blank(T("Timberborn.BaseComponentSystem", "ComponentCache")); Set(cache, "_components", components);
        var index = Activator.CreateInstance(T("Timberborn.BaseComponentSystem", "TypeIndexMap"))!;
        var list = Activator.CreateInstance(T("Timberborn.Common", "ReadOnlyList`1").MakeGenericType(typeof(object)), Flags, null, [components], null)!;
        foreach (Type type in new[] { T("Timberborn.Beavers", "Beaver"), T("Timberborn.Characters", "Character"),
            T("Timberborn.WorkSystem", "Worker"), T("Timberborn.BonusSystem", "BonusManager"), T("Timberborn.StatusSystem", "StatusSubject") })
            index.GetType().GetMethod("CacheType")!.MakeGenericMethod(type).Invoke(index, [list]);
        Set(cache, "_typeIndexMap", index);
        foreach (object component in components) T("Timberborn.BaseComponentSystem", "BaseComponent").GetField("_componentCache", Flags)!.SetValue(component, cache);
    }
}
