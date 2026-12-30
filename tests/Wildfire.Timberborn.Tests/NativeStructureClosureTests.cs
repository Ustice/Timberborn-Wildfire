using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Timberborn.Resources;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Tests;

// Installed native managed methods only. No GameObject, fabricated Unity liveness or runtime policy activation.
public sealed class NativeStructureClosureTests
{
    [Fact]
    public void StackedBuildingsShareMarkersAcrossBoundariesAndKeepRepairsSeparate()
    {
        var icons = new StructureIconSpacing();
        Assert.True(icons.TryPlace(7, 7, true));
        Assert.False(icons.TryPlace(7, 7, true));
        Assert.False(icons.TryPlace(8, 8, true));
        Assert.True(icons.TryPlace(8, 8, false));
        Assert.False(icons.TryPlace(4, 10, true));
        Assert.True(icons.TryPlace(11, 7, true));
        icons.Clear();
        Assert.True(icons.TryPlace(8, 8, true));
    }

    [Fact]
    public void AdjacentRepairsStayVisibleBeforeAndAfterDemolition()
    {
        var icons = new StructureIconSpacing();
        Assert.True(icons.TryPlace(28, 19, false));
        Assert.True(icons.TryPlace(28, 18, false));
        Assert.False(icons.TryPlace(28, 18, false)); // Same column on another floor.
        Assert.True(icons.TryPlace(28, 18, true));
        Assert.False(icons.TryPlace(28, 19, true));

        icons.Clear();
        Assert.True(icons.TryPlace(28, 18, false));
    }

    [Fact]
    public void HotPathKeepsItsWarningWithoutFloatingFlamesOverEveryTile()
    {
        using var native = new NativeManagedTestContext();
        var type = native.LoadMod().GetType("Wildfire.Timberborn.FireSafety.OwnedStructureFireStatus")!;
        var create = type.GetMethod("HeatWarning", BindingFlags.Static | BindingFlags.NonPublic)!;
        foreach (string name in new[] { "Path", "Platform.Folktails", "FarmHouse.IronTeeth" })
        {
            object toggle = create.Invoke(null, [name, "Unsafe heat"])!;
            var spec = toggle.GetType().GetProperty("StatusSpecification")!.GetValue(toggle)!;
            Assert.Equal(name != "Path", spec.GetType().GetProperty("ShowFloatingIcon")!.GetValue(spec));
            Assert.Equal(true, toggle.GetType().GetProperty("IsPriorityStatus")!.GetValue(toggle));
        }
    }

    [Fact]
    public void QuietClosureRequiresBothLiveIconsAndUnderlyingDamageToMatch()
    {
        using var native = new NativeManagedTestContext();
        var type = native.LoadMod().GetType("Wildfire.Timberborn.FireSafety.OwnedStructureFireStatus")!;
        var status = RuntimeHelpers.GetUninitializedObject(type);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        bool Matches(bool damaged, bool hot, bool grouped = false) =>
            (bool)type.GetMethod("Matches", flags)!.Invoke(status, [damaged, hot, grouped])!;
        Assert.True(Matches(false, false));
        Assert.False(Matches(false, true));

        var toggle = native.LoadNative("Timberborn.StatusSystem").GetType("Timberborn.StatusSystem.StatusToggle")!;
        var damage = RuntimeHelpers.GetUninitializedObject(toggle);
        Set(status, "_danger", RuntimeHelpers.GetUninitializedObject(toggle));
        Set(status, "_damage", damage);
        Set(status, "_localDanger", RuntimeHelpers.GetUninitializedObject(toggle));
        Set(status, "_localDamage", RuntimeHelpers.GetUninitializedObject(toggle));
        int writes = 0;
        Action verify = () => writes++;
        void Apply(bool damaged, bool hot, bool grouped = false) =>
            type.GetMethod("Apply", flags)!.Invoke(status, [damaged, hot, grouped, verify]);
        Apply(false, true);
        Apply(false, true);
        Assert.Equal(1, writes);
        Assert.True(Matches(false, true));
        Assert.False(Matches(true, true));
        Apply(true, true, true);
        Assert.Equal(3, writes);
        Assert.True(Matches(true, true, true));
        Assert.False(Matches(true, true));
        Apply(true, true);
        Assert.True(Matches(true, true));
        Apply(true, false, true);
        Assert.True(Matches(true, false, true));
        Assert.False(Matches(true, false));
        Apply(true, false);
        Assert.True(Matches(true, false));
        toggle.GetMethod("Deactivate")!.Invoke(damage, null);
        Assert.False(Matches(true, false));
        Assert.False(Matches(false, false));
        Apply(false, false);
        Assert.True(Matches(false, false));
    }

    [Fact]
    public void OwnedBlockerIsIdempotentAndCannotRemoveAnotherOwnersClosure()
    {
        using var f = new Fixture();
        var fire = new object();
        var other = new object();
        int blocked = 0, unblocked = 0;
        f.BlockType.GetEvent("ObjectBlocked")!.AddEventHandler(f.Blockable, (EventHandler)((_, _) => blocked++));
        f.BlockType.GetEvent("ObjectUnblocked")!.AddEventHandler(f.Blockable, (EventHandler)((_, _) => unblocked++));
        f.Block(fire); f.Block(fire); f.Block(other);
        Assert.False(f.Unblocked);
        Assert.Equal(1, blocked);
        f.Unblock(fire); f.Unblock(fire); f.Unblock(new object());
        Assert.False(f.Unblocked);
        Assert.Equal(0, unblocked);
        f.Unblock(other); f.Unblock(other);
        Assert.True(f.Unblocked);
        Assert.Equal(1, unblocked);
    }

    [Fact]
    public void ActualNativePlayerPauseAndFireBlockerRemainIndependentInEitherReleaseOrder()
    {
        using var f = new Fixture();
        var type = f.Native.LoadNative("Timberborn.Buildings").GetType("Timberborn.Buildings.PausableBuilding")!;
        var pause = RuntimeHelpers.GetUninitializedObject(type);
        Set(pause, "_blockableObject", f.Blockable);
        var status = f.Native.LoadNative("Timberborn.StatusSystem").GetType("Timberborn.StatusSystem.StatusToggle")!;
        Set(pause, "_pauseStatusToggle", RuntimeHelpers.GetUninitializedObject(status));
        var fire = new object();
        type.GetMethod("Pause")!.Invoke(pause, null);
        f.Block(fire); f.Unblock(fire);
        Assert.Equal(true, type.GetProperty("Paused")!.GetValue(pause));
        Assert.False(f.Unblocked);
        f.Block(fire);
        type.GetMethod("Resume")!.Invoke(pause, null);
        Assert.Equal(false, type.GetProperty("Paused")!.GetValue(pause));
        Assert.False(f.Unblocked);
        f.Unblock(fire);
        Assert.True(f.Unblocked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeCallbackFailureAfterBlockerMutationRequiresSharedGuardFailStop(bool unblocking)
    {
        using var f = new Fixture();
        var owner = new object();
        if (unblocking) f.Block(owner);
        var cause = new ApplicationException("native closure observer failed");
        int callbacks = 0;
        f.BlockType.GetEvent(unblocking ? "ObjectUnblocked" : "ObjectBlocked")!.AddEventHandler(
            f.Blockable, (EventHandler)((_, _) => { callbacks++; throw cause; }));
        var guard = new NativeResourceTransaction();
        Action mutation = () => { if (unblocking) f.Unblock(owner); else f.Block(owner); };
        var error = Assert.Throws<TargetInvocationException>(() => guard.TransferInventory(mutation));
        Assert.Same(cause, error.InnerException);
        Assert.Equal(unblocking, f.Unblocked); // Mutation preceded the native event failure.
        Assert.True(guard.IsIndeterminate);
        Assert.Throws<InvalidOperationException>(() => guard.TransferInventory(mutation));
        Assert.Throws<InvalidOperationException>(guard.ThrowIfSaveUnsafe);
        Assert.Equal(1, callbacks);
    }

    [Fact]
    public void NativeWorkplaceBlockedHandlerActuallyUnemploysAssignedWorkers()
    {
        using var f = new Fixture();
        var assembly = f.Native.LoadNative("Timberborn.WorkSystem");
        var workplaceType = assembly.GetType("Timberborn.WorkSystem.Workplace")!;
        var workerType = assembly.GetType("Timberborn.WorkSystem.Worker")!;
        var workplace = RuntimeHelpers.GetUninitializedObject(workplaceType);
        var workers = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(workerType))!;
        var worker = RuntimeHelpers.GetUninitializedObject(workerType);
        Set(worker, "<Workplace>k__BackingField", workplace);
        workers.Add(worker);
        Set(workplace, "_assignedWorkers", workers);
        var callback = workplaceType.GetMethod("OnObjectBlocked", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate(typeof(EventHandler), workplace);
        f.BlockType.GetEvent("ObjectBlocked")!.AddEventHandler(f.Blockable, callback);
        int gotUnemployed = 0;
        workerType.GetEvent("GotUnemployed")!.AddEventHandler(worker,
            (EventHandler<EventArgs>)((_, _) => gotUnemployed++));
        f.Block(new object());
        Assert.Empty(workers);
        Assert.Null(workerType.GetProperty("Workplace")!.GetValue(worker));
        Assert.Equal(1, gotUnemployed);
        // The native closure mechanism intentionally changes employment. It does not preserve a donor job.
    }

    [Fact]
    public void NativeConstructionIsOnRequiresAllOwnersToReleaseClosure()
    {
        using var f = new Fixture();
        var assembly = f.Native.LoadNative("Timberborn.ConstructionSites");
        var type = assembly.GetType("Timberborn.ConstructionSites.ConstructionSite")!;
        var site = RuntimeHelpers.GetUninitializedObject(type);
        Set(site, "_blockableObject", f.Blockable);
        Set(site, "_constructionSiteValidators", Activator.CreateInstance(typeof(List<>).MakeGenericType(
            assembly.GetType("Timberborn.ConstructionSites.IConstructionSiteValidator")!))!);
        bool IsOn() => (bool)type.GetProperty("IsOn")!.GetValue(site)!;
        Assert.True(IsOn());
        var helper = f.Native.LoadMod().GetType("Wildfire.Timberborn.FireSafety.ConstructionFireBlock")!;
        var fire = Activator.CreateInstance(helper, BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, [f.Blockable], culture: null)!;
        void SetFire(bool blocked) => helper.GetMethod("SetBlocked", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(fire, [blocked]);
        var user = new object();
        SetFire(true); SetFire(true); f.Block(user);
        Assert.False(IsOn());
        SetFire(false); SetFire(false);
        Assert.False(IsOn());
        f.Unblock(user);
        Assert.True(IsOn());
    }

    [Theory]
    [InlineData(0, 0, 0, false)]
    [InlineData(15, 0, 0, false)] // Intact cold fuel never blocks ordinary construction.
    [InlineData(0, 4, 0, false)]
    [InlineData(0, 5, 0, true)] // Residual heat blocks even after fuel is exhausted.
    [InlineData(0, 0, 1, true)] // Flames block even below the heat threshold.
    [InlineData(3, 4, 3, true)] // The actual unsafe native-repair fixture.
    public void ConstructionDangerIncludesFlamesAndResidualHeat(int fuel, int heat, int burning, bool expected)
    {
        using var native = new NativeManagedTestContext();
        var helper = native.LoadMod().GetType("Wildfire.Timberborn.FireSafety.ConstructionFireBlock")!;
        ushort cell = (ushort)(fuel | heat << 4 | burning << 13);
        Assert.Equal(expected, helper.GetMethod("Dangerous", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [cell]));
    }

    private static void Set(object target, string field, object value) => target.GetType()
        .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);
    private sealed class Fixture : IDisposable
    {
        internal readonly NativeManagedTestContext Native = new();
        internal readonly Type BlockType;
        internal readonly object Blockable;
        internal Fixture()
        {
            BlockType = Native.LoadNative("Timberborn.BlockingSystem").GetType("Timberborn.BlockingSystem.BlockableObject")!;
            Blockable = Activator.CreateInstance(BlockType)!;
        }
        internal bool Unblocked => (bool)BlockType.GetProperty("IsUnblocked")!.GetValue(Blockable)!;
        internal void Block(object owner) => BlockType.GetMethod("Block")!.Invoke(Blockable, [owner]);
        internal void Unblock(object owner) => BlockType.GetMethod("Unblock")!.Invoke(Blockable, [owner]);
        public void Dispose() => Native.Dispose();
    }
}
