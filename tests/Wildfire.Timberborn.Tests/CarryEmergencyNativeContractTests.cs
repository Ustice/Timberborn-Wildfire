using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Core;
using Wildfire.Timberborn.Beavers.Emergency;
using static Wildfire.Timberborn.Tests.NativeCarryActor;

namespace Wildfire.Timberborn.Tests;

/// <summary>Exercises installed behavior ownership and movement contracts without a Unity scene.</summary>
public sealed class CarryEmergencyNativeContractTests
{
    [Fact]
    public void LoadedEscapeChecksOnlyUnfinishedCornersAndRequiresARemainingRoute()
    {
        using var native = new NativeManagedTestContext();
        var mod = native.LoadMod();
        var follower = RuntimeHelpers.GetUninitializedObject(native.LoadNative("Timberborn.CharacterMovementSystem")
            .GetType("Timberborn.CharacterMovementSystem.PathFollower", true)!);
        var corner = native.LoadNative("Timberborn.Navigation").GetType("Timberborn.Navigation.PathCorner", true)!;
        var constructor = corner.GetConstructors().Single();
        var vector = constructor.GetParameters()[0].ParameterType;
        object Position(float x) => Activator.CreateInstance(vector, x, 0f, .5f)!;

        var path = Array.CreateInstance(corner, 3);
        for (int i = 0; i < 3; i++)
            path.SetValue(constructor.Invoke([Position(i == 2 ? 3.5f : i + .5f), 1f, 0]), i);
        var air = new uint[8];
        var field = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.FireSafety.FireFieldObservation", true)!,
            4, 1, 2, new ushort[8], air)!;
        var check = mod.GetType("Wildfire.Timberborn.FireSafety.FireSafetyField", true)!
            .GetMethod("CheckRemainingPath", BindingFlags.Static | BindingFlags.NonPublic)!;
        bool Safe() => (bool)check.Invoke(null, [field, Position(2.1f), follower, true])!;

        // The worker has turned past the middle tile. A new plume behind
        // them must not send them back to the start of the turn.
        uint smoke = new WildfireTransportFieldState(0, 7, 0, 0, 0, false).Pack();
        air[1] = smoke;
        Assert.False(Safe());
        Set(follower, "_pathCorners", path);
        Set(follower, "_nextCornerIndex", 1);
        Assert.False(Safe());
        Set(follower, "_nextCornerIndex", 2);
        Assert.True(Safe());
        air[7] = smoke; // At head height on the final tile.
        Assert.False(Safe());
        air[7] = 0;
        Set(follower, "_nextCornerIndex", path.Length);
        Assert.False(Safe());
    }

    [Fact]
    public void FailedHandoffPausesForeignNativeWalkWithoutCreatingArrival()
    {
        using var actor = new NativeCarryActor(true);
        var walker = actor.Walker;
        var manager = actor.Manager;
        var follower = RuntimeHelpers.GetUninitializedObject(actor.T("CharacterMovementSystem.PathFollower"));
        var destination = RuntimeHelpers.GetUninitializedObject(actor.T("WalkingSystem.PositionDestination"));
        var path = Array.CreateInstance(actor.T("Navigation.PathCorner"), 1);
        Set(follower, "_pathCorners", path);
        Set(walker, "_currentDestination", destination);
        Set(walker, "<PathFollower>k__BackingField", follower);
        var guard = actor.Paths!.Target!;
        var freeze = guard.GetType().GetMethod("FreezeFailedMovement", BindingFlags.Instance | BindingFlags.NonPublic)!;
        freeze.Invoke(guard, null);
        Assert.False(actor.MoverEnabled);
        Assert.Same(destination, Field(walker, "_currentDestination"));
        Assert.Same(path, Field(follower, "_pathCorners"));
        Assert.Same(actor.Delivery, Field(manager, "_runningExecutor"));
        Assert.Equal(false, walker.GetType().GetMethod("Stopped")!.Invoke(walker, null));
        // When exact emergency ownership remains, coherent native cleanup is allowed. The native
        // animation dependency is deliberately absent and throws only after destination is cleared.
        Set(manager, "_runningExecutor", actor.Emergency);
        Assert.Throws<TargetInvocationException>(() => freeze.Invoke(guard, null));
        Assert.Null(Field(walker, "_currentDestination"));
    }

    [Fact]
    public void ReviewedNativeFieldsSwapByIdentityAndRejectForeignOwner()
    {
        using var native = new NativeManagedTestContext();
        string managed = native.ManagedPath;
        var mod = native.LoadFromAssemblyPath(typeof(CarryEmergencyBuild).Assembly.Location);
        var accessType = mod.GetType("Wildfire.Timberborn.Beavers.Emergency.CarryEmergencyBehaviorAccess")!;
        var access = accessType.GetMethod("CreateVerified")!.Invoke(null, null)!;
        var behaviorAssembly = native.LoadFromAssemblyPath(Path.Combine(managed, "Timberborn.BehaviorSystem.dll"));
        var managerType = behaviorAssembly.GetType("Timberborn.BehaviorSystem.BehaviorManager")!;
        var carrying = native.LoadFromAssemblyPath(Path.Combine(managed, "Timberborn.Carrying.dll"));
        var walking = native.LoadFromAssemblyPath(Path.Combine(managed, "Timberborn.WalkingSystem.dll"));
        var manager = RuntimeHelpers.GetUninitializedObject(managerType);
        var carry = RuntimeHelpers.GetUninitializedObject(carrying.GetType("Timberborn.Carrying.CarryRootBehavior")!);
        var walk = RuntimeHelpers.GetUninitializedObject(walking.GetType("Timberborn.WalkingSystem.WalkToAccessibleExecutor")!);
        var emergency = RuntimeHelpers.GetUninitializedObject(mod.GetType("Wildfire.Timberborn.Beavers.Emergency.WildfireCarryEmergencyExecutor")!);
        var executor = managerType.GetField("_runningExecutor", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var elapsed = managerType.GetField("_runningExecutorElapsedTime", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var returns = managerType.GetField("_returnToBehavior", BindingFlags.Instance | BindingFlags.NonPublic)!;
        managerType.GetField("_runningBehavior", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(manager, carry);
        executor.SetValue(manager, walk);
        elapsed.SetValue(manager, 20f);
        returns.SetValue(manager, true);
        Assert.Equal(true, accessType.GetMethod("IsNativeDelivery")!.Invoke(access, new[] { manager, carry, walk }));
        executor.SetValue(manager, null); // ProcessBehaviors is deciding a new native carrying launch.
        Assert.Equal(false, accessType.GetMethod("IsNativeDelivery")!.Invoke(access, new[] { manager, carry, walk }));
        executor.SetValue(manager, walk);
        var replace = accessType.GetMethod("Replace")!;
        replace.Invoke(access, new[] { manager, carry, walk, emergency, false });
        Assert.Same(emergency, executor.GetValue(manager));
        Assert.Equal(0f, elapsed.GetValue(manager));
        Assert.Equal(false, returns.GetValue(manager));
        // The wrong expected owner must fail before any field is changed.
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() =>
            replace.Invoke(access, new[] { manager, carry, walk, emergency, true })).InnerException);
        Assert.Same(emergency, executor.GetValue(manager));
        Assert.Equal(false, returns.GetValue(manager));
        var foreignCarry = RuntimeHelpers.GetUninitializedObject(carry.GetType());
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() =>
            replace.Invoke(access, new[] { manager, foreignCarry, emergency, walk, true })).InnerException);
        Assert.Same(emergency, executor.GetValue(manager));
        replace.Invoke(access, new[] { manager, carry, emergency, walk, true });
        Assert.Same(walk, executor.GetValue(manager));
        Assert.Equal(true, returns.GetValue(manager));

        // Read the real native progress fields without invoking movement or Unity engine behavior.
        var movement = native.LoadFromAssemblyPath(Path.Combine(managed, "Timberborn.CharacterMovementSystem.dll"));
        var followerType = movement.GetType("Timberborn.CharacterMovementSystem.PathFollower")!;
        var follower = RuntimeHelpers.GetUninitializedObject(followerType);
        var navigation = native.LoadFromAssemblyPath(Path.Combine(managed, "Timberborn.Navigation.dll"));
        var cornerType = navigation.GetType("Timberborn.Navigation.PathCorner")!;
        var cornerConstructor = cornerType.GetConstructors().Single();
        var vector = Activator.CreateInstance(cornerConstructor.GetParameters()[0].ParameterType)!;
        var path = Array.CreateInstance(cornerType, 3);
        for (int index = 0; index < path.Length; index++)
            path.SetValue(cornerConstructor.Invoke(new[] { vector, 1f, (index + 1) * 10 }), index);
        followerType.GetField("_pathCorners", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(follower, path);
        var next = followerType.GetField("_nextCornerIndex", BindingFlags.Instance | BindingFlags.NonPublic)!;
        next.SetValue(follower, 2);
        var readPath = accessType.GetMethod("ReadRemainingPath")!;
        var remaining = (Array)readPath.Invoke(access, new[] { follower })!;
        Assert.Single(remaining.Cast<object>());
        Assert.Equal(30, cornerType.GetProperty("GroupId")!.GetValue(remaining.GetValue(0)));
        next.SetValue(follower, 0);
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => readPath.Invoke(access, new[] { follower })).InnerException);

        var executorType = behaviorAssembly.GetType("Timberborn.BehaviorSystem.IExecutor")!;
        var duplicates = Array.CreateInstance(executorType, 2);
        duplicates.SetValue(emergency, 0);
        duplicates.SetValue(RuntimeHelpers.GetUninitializedObject(emergency.GetType()), 1);
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() =>
            accessType.GetMethod("VerifyExecutorIdentity")!.Invoke(access, new object[] { duplicates, emergency })).InnerException);
    }

}
