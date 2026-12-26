using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class AshHarvestDestinationTests
{
    [Theory]
    [InlineData("InDistrict")]
    [InlineData("Alternatives")]
    public void LostDistrictAssignmentDeclinesFallbackBeforeReadingNavigationOrInventories(string stage)
    {
        using var native = new NativeManagedTestContext();
        var citizenType = native.LoadNative("Timberborn.GameDistricts").GetType("Timberborn.GameDistricts.Citizen")!;
        var citizen = RuntimeHelpers.GetUninitializedObject(citizenType);
        // A reservation callback may clear assignment before fallback. Execute the real native
        // null-assignment getter and production decline path; no live GameObject or route is claimed.
        Assert.False((bool)citizenType.GetProperty("HasAssignedDistrict")!.GetValue(citizen)!);
        var sites = native.LoadMod().GetType("Wildfire.Timberborn.Resources.DistrictDeliverySites")!;
        var search = sites.GetMethod(stage, BindingFlags.Static | BindingFlags.NonPublic)!;
        var inputs = new object?[search.GetParameters().Length];
        inputs[0] = citizen;
        var offers = (IEnumerable)search.Invoke(null, inputs)!;
        Assert.Empty(offers);
    }
}
