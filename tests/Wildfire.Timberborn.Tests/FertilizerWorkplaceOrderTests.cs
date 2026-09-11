using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class FertilizerWorkplaceOrderTests
{
    [Fact]
    public void UnarmedBorrowingAtNativeListHeadDoesNotStarveFertilizerBehindIdleWork()
    {
        using var f = new NativeFertilizerSatchelFixture();
        var mod = f.Resources.GetType().Assembly;
        var workplace = RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.WorkSystem", "Workplace"));
        var fixture = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.FireBell.BorrowedDutyFixture")!)!;
        var mobilization = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.FireBell.FireBellMobilization")!,
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object?[6], null)!;
        var offer = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.FireBell.BorrowedDutyWorkplaceBehavior")!, fixture, mobilization)!;
        var fertilizer = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Fertilizer.FertilizerDesignationWorkplaceBehavior")!, new object?[4])!;
        var idle = RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.WorkSystem", "WaitInsideIdlyWorkplaceBehavior"));
        var listType = typeof(List<>).MakeGenericType(f.T("Timberborn.WorkSystem", "WorkplaceBehavior"));
        var list = (IList)Activator.CreateInstance(listType)!;
        list.Add(offer); list.Add(idle); list.Add(fertilizer);
        NativeFertilizerSatchelFixture.Set(workplace, "_workplaceBehaviors", list);
        f.AttachCache(workplace, offer, fertilizer);
        f.Call(offer, "Awake"); f.Call(fertilizer, "Awake");
        Assert.Equal(false, f.Get(offer, "IsArmed"));
        f.Call(fertilizer, "Update");
        Assert.Equal(new[] { fertilizer, offer, idle }, list.Cast<object>());
        f.Call(offer, "Update"); f.Call(fertilizer, "Update");
        Assert.Equal(new[] { fertilizer, offer, idle }, list.Cast<object>());
    }
}
