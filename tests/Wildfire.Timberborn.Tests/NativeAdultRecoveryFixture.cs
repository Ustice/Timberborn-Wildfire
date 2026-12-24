using System.Collections;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

// Water and fertilizer returns compete for the same turn. Let Timberborn build
// the adult order, including its urgent needs, before installing either return.
internal sealed class NativeAdultRecoveryFixture : IDisposable
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly NativeManagedTestContext Native = NativeManagedTestContext.ProxyContracts;
    private static readonly Type Root = GameType("BehaviorSystem.RootBehavior");
    private static readonly Lazy<Type> Probe = new(BuildDecisionProbe);
    private readonly object _entity;
    internal readonly object Manager, Recovery, Critical, Stranded;
    internal readonly IList Order;

    internal NativeAdultRecoveryFixture(Func<float>? time = null)
    {
        Order = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(Root))!;
        Manager = Create("BehaviorSystem.BehaviorManager");
        SetManager("_rootBehaviors", Order);
        ConfigureLogging();
        Critical = Create("NeedBehaviorSystem.CriticalNeederRootBehavior");
        Stranded = Create("Wandering.StrandedRootBehavior");
        InitializeAdult([
            Manager, Create("CharacterControlSystem.CharacterControlRootBehavior"), Create("MortalSystem.DeadRootBehavior"),
            Create("Carrying.CarryRootBehavior"), Create("DeathSystem.DieRootBehavior"),
            Create("BeaverContaminationSystem.ContaminateRootBehavior"), Critical, Stranded,
            Create("WorkSystem.WorkerRootBehavior"), Create("NeedBehaviorSystem.NeederRootBehavior"),
            Create("Wandering.WanderRootBehavior")
        ]);
        // Stand in for an unrelated mod's root. Neither recovery may displace it.
        Order.Insert(5, Create("Beavers.ChildRootBehavior"));

        var type = Native.LoadMod().GetType("Wildfire.Timberborn.Fertilizer.FertilizerRecoveryRoot")!;
        var clock = NativePersistenceProxy.Create(GameType("TimeSystem.IDayNightCycle"), (_, _) => time?.Invoke() ?? 0f);
        Recovery = Activator.CreateInstance(type, clock)!;
        type.GetField("_manager", Flags)!.SetValue(Recovery, Manager);
        _entity = Create("EntitySystem.EntityComponent");
        Native.AttachComponents([_entity, Recovery], GameType("EntitySystem.IPostInitializableEntity"));
    }

    internal bool Ready => (bool)Call(Recovery, "get_RecoveryReady")!;
    internal string? UnsupportedReason => (string?)Call(Recovery, "get_UnsupportedReason");
    internal int Version => (int)Order.GetType().GetField("_version", Flags)!.GetValue(Order)!;
    internal void PostInitialize() => Call(_entity, "PostInitialize");

    internal void ReinitializeWith(object behavior) =>
        InitializeAdult([.. Order.Cast<object>(), Manager, behavior]);

    private void InitializeAdult(List<object> components)
    {
        var initializer = Create("BeaverBehavior.BeaverBehaviorInitializer");
        components.Add(initializer);
        components.Add(Create("BeaverBehavior.BeaverNeedBehaviorPicker"));
        components.Add(Create("SleepSystem.SleepNeedBehavior"));
        Native.AttachComponents(components);
        if (Order.Count > 0) Order.Clear();
        initializer.GetType().GetMethod("InitializeBehaviors", Flags)!.Invoke(initializer, [true]);
    }

    private void ConfigureLogging()
    {
        SetManager("_metricsService", NativePersistenceProxy.Create(GameType("Metrics.IMetricsService"), (_, _) => false));
        SetManager("_dayNightCycle", NativePersistenceProxy.Create(GameType("TimeSystem.IDayNightCycle"), (_, _) => 0f));
        var log = GameType("Common.CyclicBuffer`1").MakeGenericType(typeof(string));
        SetManager("_timestampedBehaviorLog", Activator.CreateInstance(log, 16)!);
    }

    // Exercise the installed manager's selection loop. Only the individual
    // decisions are scripted, since real need checks require a live scene.
    internal string Arbitrate(Func<string, bool> accept, List<string> trace)
    {
        var running = Manager.GetType().GetField("_runningBehavior", Flags)!;
        var previous = running.GetValue(Manager);
        var original = Order.Cast<object>().ToArray();
        var identities = new Dictionary<object, string>();
        var decision = GameType("BehaviorSystem.Decision");
        try
        {
            Order.Clear();
            foreach (var root in original)
            {
                var name = root.GetType().Name;
                var probe = RuntimeHelpers.GetUninitializedObject(Probe.Value);
                object Decide()
                {
                    trace.Add(name);
                    return decision.GetMethod(accept(name) ? "ReleaseNextTick" : "ReleaseNow")!.Invoke(null, null)!;
                }
                Probe.Value.GetField("Callback")!.SetValue(probe, (Func<object>)Decide);
                Order.Add(probe);
                identities.Add(probe, name);
            }
            SetManager("_returnToBehavior", false);
            Call(Manager, "ProcessBehaviors");
            Assert.Equal(false, Manager.GetType().GetField("_returnToBehavior", Flags)!.GetValue(Manager));
            return identities[running.GetValue(Manager)!];
        }
        finally
        {
            running.SetValue(Manager, previous);
            Order.Clear();
            foreach (var root in original) Order.Add(root);
        }
    }

    // Only the type is shared. Each root gets its own callback and trace.
    private static Type BuildDecisionProbe()
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("RecoveryDecisionProbe"), AssemblyBuilderAccess.Run);
        var builder = assembly.DefineDynamicModule("Main").DefineType("RecoveryDecisionProbe", TypeAttributes.Public, Root);
        var callback = builder.DefineField("Callback", typeof(Func<object>), FieldAttributes.Public);
        var decide = Root.GetMethod("Decide")!;
        var method = builder.DefineMethod("Decide", MethodAttributes.Public | MethodAttributes.Virtual,
            decide.ReturnType, decide.GetParameters().Select(p => p.ParameterType).ToArray());
        var il = method.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, callback);
        il.Emit(OpCodes.Callvirt, typeof(Func<object>).GetMethod("Invoke")!);
        il.Emit(OpCodes.Unbox_Any, decide.ReturnType);
        il.Emit(OpCodes.Ret);
        builder.DefineMethodOverride(method, decide);
        return builder.CreateType()!;
    }

    private static Type GameType(string name) =>
        Native.LoadNative("Timberborn." + name.Split('.')[0]).GetType("Timberborn." + name, true)!;
    private static object Create(string name) => RuntimeHelpers.GetUninitializedObject(GameType(name));
    private static object? Call(object target, string name) => target.GetType().GetMethod(name, Flags)!.Invoke(target, null);
    private void SetManager(string field, object value) => Manager.GetType().GetField(field, Flags)!.SetValue(Manager, value);
    public void Dispose() => Native.Dispose();
}
