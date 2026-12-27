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

    private static (object District, object Stock, object Gate) RegisterFlag(NativeFertilizerSatchelFixture f)
    {
        var district = RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.GameDistricts", "DistrictCenter"));
        f.AttachCache(district, f.District);
        var (flag, stock) = f.CreateAshOutput();
        var gate = Activator.CreateInstance(f.T("Timberborn.BlockingSystem", "BlockableObject"))!;
        f.AttachCache(stock, gate, Activator.CreateInstance(f.T("Timberborn.InventorySystem", "Inventories"))!);
        f.Call(flag, "OnEnterFinishedState");
        var ids = Activator.CreateInstance(f.T("Timberborn.Common", "ReadOnlyList`1").MakeGenericType(typeof(string)),
            NativeFertilizerSatchelFixture.Flags, null, [new List<string> { "FertileAsh", "ContaminatedAsh" }], null);
        NativeFertilizerSatchelFixture.Set(f.District, "_publicInventoryRegistry",
            Activator.CreateInstance(f.T("Timberborn.InventorySystem", "InventoryRegistry"), ids));
        f.Call(f.District, "Add", stock);
        return (district, stock, gate);
    }

    [Fact]
    public void ALoadedFarmerNeverCompetesForASecondDoseEvenWhenTheFirstIsReserved()
    {
        using var f = new NativeFertilizerSatchelFixture();
        var collect = f.Mod("FertilizerStorage").GetMethod("CollectSources", BindingFlags.NonPublic | BindingFlags.Static)!;
        var sources = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(f.Inventory.GetType()))!;
        var (district, stock, gate) = RegisterFlag(f);
        f.Give(stock, 2);

        void ExpectSource(object? expected)
        {
            collect.Invoke(null, [f.Satchel, district, sources]);
            if (expected is null) Assert.Empty(sources);
            else Assert.Same(expected, Assert.Single(sources));
        }

        ExpectSource(stock);
        f.Transfer(() => Assert.True(f.Move(stock, f.Inventory)));
        ExpectSource(f.Inventory);
        f.Call(f.Inventory, "ReserveStock", f.Amount());
        ExpectSource(null);
        f.Call(f.Inventory, "UnreserveStock", f.Amount());
        ExpectSource(f.Inventory);
        f.Transfer(() => Assert.True(f.Move(f.Inventory, stock)));
        ExpectSource(stock);
        f.Call(gate, "Block", new object());
        ExpectSource(null);
        Assert.Equal(2, f.Quantity(stock));
        Assert.Equal(0, f.Consumption);
    }

    [Fact]
    public void OnlyTheOfferedSeedbedCanTakeAshAndOnlyUntilItsFirstDose()
    {
        using var f = new NativeFertilizerSatchelFixture();
        var mod = f.Resources.GetType().Assembly;
        var routine = Planter(mod, out var marks);
        var runtime = RuntimeHelpers.GetUninitializedObject(mod.GetType("Wildfire.Timberborn.Runtime.TimberbornFireRuntime")!);
        var ash = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Ash.TimberbornAshFieldService")!,
            new object?[1])!;
        NativeFertilizerSatchelFixture.Set(runtime, "_ashFieldService", ash);
        NativeFertilizerSatchelFixture.Set(routine, "_runtime", runtime);
        var finder = RuntimeHelpers.GetUninitializedObject(mod.GetType("Wildfire.Timberborn.Compatibility.NativePlanting")!);
        var grid = new FireGrid(2, 1, 2);
        var spotType = f.T("Timberborn.Planting", "PlantingSpot");
        var tileType = spotType.GetProperty("Coordinates")!.PropertyType;
        object? Offer(int x, int z)
        {
            var tile = Activator.CreateInstance(tileType, x, 0, z);
            var spot = Activator.CreateInstance(spotType, tile, "Carrot", null);
            return f.Call(routine, "PairWithPlanting", finder, spot, grid);
        }

        int terrace = grid.ToIndex(0, 0, 1);
        f.Call(marks, "AddFertilizeDesignation", terrace);
        Assert.Null(Offer(0, 0)); // Directly under the same mark.
        Assert.Null(Offer(1, 1));
        Assert.Null(Offer(2, 0)); // A linear index alone would alias the terrace.
        var site = Offer(0, 1);
        Assert.NotNull(site);
        Assert.Equal(terrace, f.Get(site, "Cell"));
        Assert.NotNull(f.Get(site, "Sowing"));
        Assert.Null(f.Get(site, "Plant"));
        f.Call(ash, "RecordApplication", terrace);
        Assert.Null(Offer(0, 1));
        Assert.Equal(true, f.Call(marks, "HasFertilizeDesignation", terrace));
    }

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

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void EmergencyGetsFirstRefusalOnlyWhileArmed(bool planter, bool bellCancelsFirst)
    {
        using var f = new NativeFertilizerSatchelFixture();
        var mod = f.Resources.GetType().Assembly;
        var workplace = RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.WorkSystem", "Workplace"));
        var bell = new NativeBrigadeOffer(mod, workplace);
        var offer = bell.Job;
        var routine = planter ? Planter(mod, out _) :
            Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Ash.TimberbornFertileAshFieldWorkplaceBehavior")!,
                new object?[1])!;
        var output = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Ash.FertileAshOutput")!)!;
        var idle = RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.WorkSystem", "WaitInsideIdlyWorkplaceBehavior"));
        var listType = typeof(List<>).MakeGenericType(f.T("Timberborn.WorkSystem", "WorkplaceBehavior"));
        var list = (IList)Activator.CreateInstance(listType)!;
        list.Add(offer); list.Add(idle); list.Add(routine);
        NativeFertilizerSatchelFixture.Set(workplace, "_workplaceBehaviors", list);
        var flag = Activator.CreateInstance(f.T("Timberborn.Gathering", "GathererFlag"))!;
        var allowed = (HashSet<string>)flag.GetType().GetField("_allowedGatherables", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(flag)!;
        allowed.Add("FertileAshField");
        f.AttachCache(workplace, offer, routine, output, flag, TerrainRange(f),
            RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.WorkSystem", "NothingToDoInRangeStatus")),
            RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.Gathering", "GatherablePrioritizer")),
            RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.BlockSystem", "BlockObject")));
        f.Call(offer, "Awake"); f.Call(routine, "Awake");
        f.Call(output, "PostInitializeEntity");
        Assert.Equal(false, f.Get(offer, "IsArmed"));
        f.Call(routine, "Update");
        Assert.Equal(new[] { routine, offer, idle }, list.Cast<object>());
        f.Call(offer, "Update"); f.Call(routine, "Update");
        Assert.Equal(new[] { routine, offer, idle }, list.Cast<object>());
        bell.Ringing = true;
        Assert.Equal(true, f.Get(offer, "IsArmed"));
        f.Call(offer, "Update");
        f.Call(routine, "Update");
        Assert.Equal(new[] { offer, routine, idle }, list.Cast<object>());
        // Either job can observe the cancellation first. Only one check
        // should be needed to restore the ordinary order.
        bell.Ringing = false;
        int checks = bell.Checks;
        f.Call(bellCancelsFirst ? offer : routine, "Update");
        Assert.Equal(checks + 1, bell.Checks);
        Assert.Equal(new[] { routine, offer, idle }, list.Cast<object>());
        f.Call(bellCancelsFirst ? routine : offer, "Update");
        Assert.Equal(new[] { routine, offer, idle }, list.Cast<object>());
    }
}
