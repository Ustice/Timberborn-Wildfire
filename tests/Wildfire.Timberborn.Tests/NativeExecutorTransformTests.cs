using System.Reflection;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeExecutorTransformTests
{
    [Theory]
    [InlineData("FireResponse.WardenExecutor")]
    [InlineData("Ash.AshHarvestExecutor")]
    [InlineData("FireBell.BorrowedDutyExecutor")]
    [InlineData("Beavers.Emergency.WildfireCarryEmergencyExecutor")]
    public void ActualExecutorAwakeBindsNativeCachedTransformWithoutLookingForADecorator(string name)
    {
        using var native = new NativeManagedTestContext();
        var mod = native.LoadMod();
        Type T(string assembly, string type) => native.LoadNative(assembly).GetType(assembly + "." + type)!;
        var resources = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Resources.NativeResourceCoordinator")!)!;
        var type = mod.GetType("Wildfire.Timberborn." + name)!;
        object executor = name switch
        {
            "FireResponse.WardenExecutor" => Activator.CreateInstance(type, null, null, resources, null, null)!,
            "Ash.AshHarvestExecutor" => Activator.CreateInstance(type, null, null, resources, null, null, null)!,
            "FireBell.BorrowedDutyExecutor" => Activator.CreateInstance(type, null, resources, null, null, null)!,
            _ => Activator.CreateInstance(type,
                Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Beavers.Emergency.CarryEmergencySession")!), null, null, resources)!
        };
        var components = new List<object> { executor };
        foreach (var (assembly, component) in new[]
        {
            ("Timberborn.EntitySystem", "EntityComponent"),
            ("Timberborn.WalkingSystem", "Walker"),
            ("Timberborn.WalkingSystem", "WalkerMover"),
            ("Timberborn.WalkingSystem", "WalkToPositionExecutor"),
            ("Timberborn.WalkingSystem", "WalkToAccessibleExecutor"),
            ("Timberborn.BehaviorSystem", "BehaviorManager"),
            ("Timberborn.CharacterNavigation", "Navigator"),
            ("Timberborn.InventorySystem", "GoodReserver"),
            ("Timberborn.Carrying", "GoodCarrier"),
            ("Timberborn.Carrying", "CarryRootBehavior"),
            ("Timberborn.WorkSystem", "Worker"),
            ("Timberborn.WorkSystem", "WorkerWorkingHours"),
            ("Timberborn.WorkSystem", "WorkRefuser"),
            ("Timberborn.NeedSystem", "NeedManager"),
            ("Timberborn.MortalSystem", "Mortal"),
            ("Timberborn.GameDistricts", "Citizen"),
            ("Timberborn.Characters", "Character"),
            ("Timberborn.CharacterControlSystem", "ControllableCharacter"),
            ("Timberborn.EnterableSystem", "Enterer")
        }) components.Add(RuntimeHelpers.GetUninitializedObject(T(assembly, component)));
        components.Add(Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.FireResponse.WardenEquipment")!, resources)!);
        components.Add(Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.FireBell.BorrowedDutyBehavior")!, resources, null, null)!);

        var transformType = native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Transform")!;
        // A reference sentinel only: no Unity liveness or transform.position call is fabricated.
        var cachedTransform = RuntimeHelpers.GetUninitializedObject(transformType);
        var baseType = T("Timberborn.BaseComponentSystem", "BaseComponent");
        native.AttachComponents(components, transformType, T("Timberborn.BehaviorSystem", "IExecutor"));
        var cache = baseType.GetField("_componentCache", Flags)!.GetValue(executor)!;
        cache.GetType().GetField("<CachedTransform>k__BackingField", Flags)!.SetValue(cache, cachedTransform);
        if (name == "Beavers.Emergency.WildfireCarryEmergencyExecutor")
        {
            var session = type.GetField("_session", Flags)!.GetValue(executor)!;
            session.GetType().GetField("<AdmissionsEnabled>k__BackingField", Flags)!.SetValue(session, true);
        }

        Assert.Same(cachedTransform, baseType.GetProperty("Transform")!.GetValue(executor));
        Assert.Null(baseType.GetMethod("GetComponent")!.MakeGenericMethod(transformType).Invoke(executor, null));
        type.GetMethod("Awake")!.Invoke(executor, null); // Actual production wiring, including actual native path-event subscription.
        if (name == "Beavers.Emergency.WildfireCarryEmergencyExecutor")
        {
            var emergencyWalk = type.GetField("_walk", Flags)!.GetValue(executor)!;
            Assert.Same(cachedTransform, emergencyWalk.GetType().GetField("_transform", Flags)!.GetValue(emergencyWalk));
            return; // Emergency keeps its explicit native carrying ownership protocol.
        }
        var walkField = name == "Ash.AshHarvestExecutor" ? "_ownedWalk" : "_movement";
        var walk = type.GetField(walkField, Flags)!.GetValue(executor)!;
        var driver = walk.GetType().GetField("_driver", Flags)!.GetValue(walk)!;
        Assert.Same(cachedTransform, driver.GetType().GetField("_transform", Flags)!.GetValue(driver));
        var walker = components.Single(c => c.GetType() == T("Timberborn.WalkingSystem", "Walker"));
        var mover = components.Single(c => c.GetType() == T("Timberborn.WalkingSystem", "WalkerMover"));
        var enabled = baseType.GetField("<Enabled>k__BackingField", Flags)!;
        void Call(string method) => walk.GetType().GetMethod(method, Flags)!.Invoke(walk, null);
        // Real native pause operations must not revive a mover disabled by another owner.
        enabled.SetValue(mover, false);
        Call("RejectRoute");
        Call("ReleasePause");
        Assert.Equal(false, enabled.GetValue(mover));
        enabled.SetValue(mover, true);
        Call("RejectRoute");
        Assert.Equal(false, enabled.GetValue(mover));
        Call("ReleasePause");
        Assert.Equal(true, enabled.GetValue(mover));

        var started = walker.GetType().GetEvent("StartedNewPath")!;
        var handlers = walker.GetType().GetField("StartedNewPath", Flags)!;
        Assert.Single(((Delegate)handlers.GetValue(walker)!).GetInvocationList());
        int otherCalls = 0;
        Action other = () => otherCalls++;
        var parameters = started.EventHandlerType!.GetMethod("Invoke")!.GetParameters()
            .Select(p => Expression.Parameter(p.ParameterType)).ToArray();
        var otherHandler = Expression.Lambda(started.EventHandlerType,
            Expression.Invoke(Expression.Constant(other)), parameters).Compile();
        started.AddEventHandler(walker, otherHandler);
        // Actual native event dispatch in the idle phase avoids every engine-bound position read.
        ((Delegate)handlers.GetValue(walker)!).DynamicInvoke(walker, null);
        Assert.Equal(1, otherCalls);
        Call("Dispose");
        Call("Dispose");
        Assert.Same(otherHandler, Assert.Single(((Delegate)handlers.GetValue(walker)!).GetInvocationList()));
        ((Delegate)handlers.GetValue(walker)!).DynamicInvoke(walker, null);
        Assert.Equal(2, otherCalls);
    }

    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
}
