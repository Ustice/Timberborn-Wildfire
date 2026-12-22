using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed class FertilizerWorkplaceOrderTests
{
    private static object Planter(Assembly mod, out object marks)
    {
        marks = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Tools.TimberbornFertilizeDesignationService")!,
            new object?[1])!;
        return Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Fertilizer.FertilizerDesignationWorkplaceBehavior")!,
            marks, null, null, null, null)!;
    }

    private static object TerrainRange(NativeFertilizerSatchelFixture f) =>
        Activator.CreateInstance(f.T("Timberborn.BuildingsNavigation", "BuildingTerrainRange"), new object?[3])!;

    [Fact]
    public void NativeNavigationAndReconstructionInvalidateThePlantersOutline()
    {
        using var f = new NativeFertilizerSatchelFixture();
        var workplace = RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.WorkSystem", "Workplace"));
        var area = TerrainRange(f);
        var routine = Planter(f.Resources.GetType().Assembly, out var marks);
        f.AttachCache(workplace, area, routine);
        f.Call(routine, "Awake");
        f.Call(routine, "OnEnterFinishedState");
        f.Call(marks, "AddFertilizeDesignation", 0);
        f.Call(marks, "AddFertilizeDesignation", 1);
        var tiles = area.GetType().GetField("_range", NativeFertilizerSatchelFixture.Flags)!.GetValue(area)!;
        void SetPath(int x)
        {
            // Stand in for the pathfinder, which requires a loaded game.
            f.Call(tiles, "Clear");
            f.Call(tiles, "Add", Activator.CreateInstance(tiles.GetType().GenericTypeArguments[0], x, 0, 0));
            NativeFertilizerSatchelFixture.Set(area, "_dirty", false);
        }
        int Read() => Assert.Single((IReadOnlyList<int>)f.Call(routine, "LocalPlots", new FireGrid(2, 1, 1))!);
        SetPath(0);
        Assert.Equal(0, Read());
        f.Call(area, "OnNavMeshUpdated", Activator.CreateInstance(f.T("Timberborn.Navigation", "NavMeshUpdate")));
        SetPath(1);
        Assert.Equal(1, Read());
        f.Call(routine, "OnExitFinishedState");
        SetPath(0);
        f.Call(routine, "OnEnterFinishedState");
        Assert.Equal(0, Read());
    }

    [Fact]
    public void ATrialDonorCannotPreemptNormalWorkWithoutProcessOptIn()
    {
        using var f = new NativeFertilizerSatchelFixture();
        var workplace = RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.WorkSystem", "Workplace"));
        var offer = f.BrigadeOffer(out var fixture, optIn: false);
        f.AttachCache(workplace, offer);
        f.Call(offer, "Awake");
        NativeFertilizerSatchelFixture.Set(fixture, "_donor", workplace);
        Assert.Equal(false, f.Get(offer, "IsArmed"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EmergencyGetsFirstRefusalOnlyWhileArmed(bool planter)
    {
        using var f = new NativeFertilizerSatchelFixture();
        var mod = f.Resources.GetType().Assembly;
        var workplace = RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.WorkSystem", "Workplace"));
        var offer = f.BrigadeOffer(out var fixture);
        var routine = planter ? Planter(mod, out _) :
            Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Ash.TimberbornFertileAshFieldWorkplaceBehavior")!,
                new object?[1])!;
        var output = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Ash.FertileAshOutput")!)!;
        var idle = RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.WorkSystem", "WaitInsideIdlyWorkplaceBehavior"));
        var listType = typeof(List<>).MakeGenericType(f.T("Timberborn.WorkSystem", "WorkplaceBehavior"));
        var list = (IList)Activator.CreateInstance(listType)!;
        list.Add(offer); list.Add(idle); list.Add(routine);
        NativeFertilizerSatchelFixture.Set(workplace, "_workplaceBehaviors", list);
        f.AttachCache(workplace, offer, routine, output, TerrainRange(f),
            RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.WorkSystem", "NothingToDoInRangeStatus")),
            RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.Gathering", "GatherablePrioritizer")),
            RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.BlockSystem", "BlockObject")));
        f.Call(offer, "Awake"); f.Call(routine, "Awake");
        Assert.Equal(false, f.Get(offer, "IsArmed"));
        f.Call(routine, "Update");
        Assert.Equal(new[] { routine, offer, idle }, list.Cast<object>());
        f.Call(offer, "Update"); f.Call(routine, "Update");
        Assert.Equal(new[] { routine, offer, idle }, list.Cast<object>());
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
