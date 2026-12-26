using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

internal sealed class NativeCarryActor : IDisposable
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private readonly NativeManagedTestContext _native = new();
    private readonly object _mover;

    internal object Emergency { get; }
    internal object Manager { get; }
    internal object Delivery { get; }
    internal object Session { get; }
    internal object Walker { get; }
    internal object Hands { get; }
    internal object Character { get; }
    internal object Reserver { get; }
    internal Delegate? Paths => (Delegate?)Field(Walker, "StartedNewPath");
    internal bool MoverEnabled => (bool)T("BaseComponentSystem.BaseComponent").GetProperty("Enabled")!.GetValue(_mover)!;
    internal string Phase => Emergency.GetType().GetProperty("Phase")!.GetValue(Emergency)!.ToString()!;

    internal NativeCarryActor(bool enabled)
    {
        Type Mod(string name) => _native.LoadMod().GetType("Wildfire.Timberborn." + name, true)!;
        object Blank(string name) => RuntimeHelpers.GetUninitializedObject(T(name));
        var resources = Activator.CreateInstance(Mod("Resources.NativeResourceCoordinator"))!;
        var runtime = RuntimeHelpers.GetUninitializedObject(Mod("Runtime.TimberbornFireRuntime"));
        Set(runtime, "_resources", resources);
        var field = Activator.CreateInstance(Mod("FireSafety.FireSafetyField"), runtime, null, null, null);
        Session = Activator.CreateInstance(Mod("Beavers.Emergency.CarryEmergencySession"))!;
        Set(Session, "<AdmissionsEnabled>k__BackingField", enabled);
        Emergency = Activator.CreateInstance(Mod("Beavers.Emergency.WildfireCarryEmergencyExecutor"),
            Session, field, null, resources)!;
        Walker = Blank("WalkingSystem.Walker");
        _mover = Blank("WalkingSystem.WalkerMover");
        Manager = Blank("BehaviorSystem.BehaviorManager");
        var carry = Blank("Carrying.CarryRootBehavior");
        Delivery = Blank("WalkingSystem.WalkToAccessibleExecutor");
        Hands = Blank("Carrying.GoodCarrier");
        Character = Blank("Characters.Character");
        Reserver = Blank("InventorySystem.GoodReserver");
        Set(Character, "<Alive>k__BackingField", true);
        _native.AttachComponents([Emergency, Manager, carry, Walker, _mover, Blank("EntitySystem.EntityComponent"),
            Blank("WalkingSystem.WalkToPositionExecutor"), Delivery,
            Hands, Reserver, Character,
            Blank("CharacterControlSystem.ControllableCharacter"), Blank("EnterableSystem.Enterer"), Blank("NeedSystem.NeedManager")],
            T("BehaviorSystem.IExecutor"));
        T("BaseComponentSystem.BaseComponent").GetField("<Enabled>k__BackingField", Flags)!.SetValue(_mover, true);
        Call("Awake");
        Set(Manager, "_runningBehavior", carry);
        Set(Manager, "_runningExecutor", Delivery);
    }

    // Saved phase, reason and time from the day 80 loaded tower operator.
    internal void LoadHeld()
    {
        var save = NewSave();
        var saver = Activator.CreateInstance(T("WorldPersistence.EntitySaver"), save)!;
        var key = Activator.CreateInstance(T("WorldPersistence.ComponentKey"), "Wildfire.CarryEmergency");
        var component = NativeInjuryFixture.Call(saver, "GetComponent", key)!;
        void Write<TValue>(string name, TValue value)
        {
            var property = Activator.CreateInstance(T("Persistence.PropertyKey`1").MakeGenericType(typeof(TValue)), name);
            NativeInjuryFixture.Call(component, "Set", property, value);
        }
        Write("Version", 1);
        Write("Phase", 2);
        Write("Reason", 4);
        Write("Hours", .09375f);
        Load(save);
    }

    private object NewSave() => Activator.CreateInstance(T("WorldSerialization.SerializedEntity"), Guid.NewGuid(), "Carrier")!;

    internal object Save()
    {
        var save = NewSave();
        Call("Save", Activator.CreateInstance(T("WorldPersistence.EntitySaver"), save)!);
        return save;
    }

    internal void Load(object save)
    {
        Set(Manager, "_runningExecutor", Emergency);
        Call("Load", Activator.CreateInstance(T("WorldPersistence.EntityLoader"), save)!);
    }

    internal Type T(string name) => _native.LoadNative("Timberborn." + name.Split('.')[0]).GetType("Timberborn." + name, true)!;
    internal static object? Field(object target, string name) => target.GetType().GetField(name, Flags)!.GetValue(target);
    internal static void Set(object target, string name, object value) => target.GetType().GetField(name, Flags)!.SetValue(target, value);
    internal void Call(string method, params object[] args) => Emergency.GetType().GetMethod(method)!.Invoke(Emergency, args);
    public void Dispose() => _native.Dispose();
}
