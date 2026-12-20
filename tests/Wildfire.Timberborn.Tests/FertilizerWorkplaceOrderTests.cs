using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class FertilizerWorkplaceOrderTests
{
    [Theory]
    [InlineData("Fertilizer.FertilizerDesignationWorkplaceBehavior", 5)]
    [InlineData("Ash.TimberbornFertileAshFieldWorkplaceBehavior", 1)]
    public void EmergencyGetsFirstRefusalOnlyWhileArmed(string type, int arguments)
    {
        using var f = new NativeFertilizerSatchelFixture();
        var mod = f.Resources.GetType().Assembly;
        var workplace = RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.WorkSystem", "Workplace"));
        var fixture = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.FireBell.BorrowedDutyFixture")!)!;
        var mobilization = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.FireBell.FireBellMobilization")!,
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object?[6], null)!;
        var offer = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.FireBell.BorrowedDutyWorkplaceBehavior")!, fixture, mobilization)!;
        var routine = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn." + type)!, new object?[arguments])!;
        var output = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Ash.FertileAshOutput")!)!;
        var idle = RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.WorkSystem", "WaitInsideIdlyWorkplaceBehavior"));
        var listType = typeof(List<>).MakeGenericType(f.T("Timberborn.WorkSystem", "WorkplaceBehavior"));
        var list = (IList)Activator.CreateInstance(listType)!;
        list.Add(offer); list.Add(idle); list.Add(routine);
        NativeFertilizerSatchelFixture.Set(workplace, "_workplaceBehaviors", list);
        f.AttachCache(workplace, offer, routine, output,
            RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.WorkSystem", "NothingToDoInRangeStatus")),
            RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.Gathering", "GatherablePrioritizer")),
            RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.BlockSystem", "BlockObject")));
        f.Call(offer, "Awake"); f.Call(routine, "Awake");
        Assert.Equal(false, f.Get(offer, "IsArmed"));
        f.Call(routine, "Update");
        Assert.Equal(new[] { routine, offer, idle }, list.Cast<object>());
        f.Call(offer, "Update"); f.Call(routine, "Update");
        Assert.Equal(new[] { routine, offer, idle }, list.Cast<object>());
        NativeFertilizerSatchelFixture.Set(fixture, "<AdmissionsEnabled>k__BackingField", true);
        NativeFertilizerSatchelFixture.Set(fixture, "_donor", workplace);
        Assert.Equal(true, f.Get(offer, "IsArmed"));
        f.Call(offer, "Update");
        f.Call(routine, "Update");
        Assert.Equal(new[] { offer, routine, idle }, list.Cast<object>());
        f.Call(fixture, "Disarm");
        f.Call(offer, "Update");
        Assert.Equal(new[] { routine, offer, idle }, list.Cast<object>());
    }
}
