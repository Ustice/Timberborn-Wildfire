using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using Wildfire.Timberborn.FireSafety;
using static Wildfire.Timberborn.Tests.NativeShorelineWaterFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeWorkshopRebuildTests
{
    [Fact]
    public void SupportedWorkshopsHavePaidConstructionAndOrdinaryRecipeAndEntranceComponents()
    {
        using var native = new NativeManagedTestContext();
        using var archive = ZipFile.OpenRead(Path.Combine(native.ManagedPath, "../StreamingAssets/Modding/Blueprints.zip"));
        string[] names = [
            "Bakery.Folktails", "Grill.Folktails", "Smelter.Folktails", "Smelter.IronTeeth",
            "Herbalist.Folktails", "GreaseFactory.IronTeeth",
            "LumberMill.Folktails", "IndustrialLumberMill.IronTeeth",
            "GearWorkshop.Folktails", "GearWorkshop.IronTeeth",
            "WoodWorkshop.Folktails", "WoodWorkshop.IronTeeth",
            "PaperMill.Folktails", "PrintingPress.Folktails"
        ];
        foreach (var name in names)
        {
            var entry = archive.Entries.Single(e => e.FullName.EndsWith($"/{name}.blueprint.json", StringComparison.Ordinal));
            using var stream = entry.Open();
            using var json = JsonDocument.Parse(stream);
            var spec = json.RootElement;
            Assert.True(TimberbornOwnedStructureRebuildApi.IsWorkshop(name), name);
            Assert.Equal(spec.TryGetProperty("MechanicalNodeSpec", out _),
                TimberbornOwnedStructureRebuildApi.IsPoweredWorkshop(name));
            Assert.True(TimberbornOwnedStructureRebuildApi.Supports(name));
            foreach (var component in new[] { "ManufactorySpec", "WorkplaceSpec", "EnterableSpec", "SimpleManufactoryBehaviorsSpec" })
                Assert.True(spec.TryGetProperty(component, out _), $"{name} requires {component}");
            Assert.NotEmpty(spec.GetProperty("BuildingSpec").GetProperty("BuildingCost").EnumerateArray());
            Assert.NotEmpty(spec.GetProperty("ManufactorySpec").GetProperty("ProductionRecipeIds").EnumerateArray());
        }
        Assert.False(TimberbornOwnedStructureRebuildApi.Supports("Bakery.Custom"));
        Assert.False(TimberbornOwnedStructureRebuildApi.Supports("Herbalist.IronTeeth"));
        Assert.False(TimberbornOwnedStructureRebuildApi.Supports("GreaseFactory.Folktails"));
        Assert.False(TimberbornOwnedStructureRebuildApi.Supports("PaperMill.Custom"));
        Assert.False(TimberbornOwnedStructureRebuildApi.Supports("LumberMill.IronTeeth"));
        Assert.False(TimberbornOwnedStructureRebuildApi.Supports("ExplosivesFactory.Folktails"));
    }

    [Fact]
    public void WorkshopWaitsForARealEntranceAndForIncomingAndStoredGoodsToClear()
    {
        using var native = new NativeManagedTestContext();
        using var inventory = new NativeShorelineWaterFixture(native);
        var entrance = Activator.CreateInstance(native.LoadNative("Timberborn.EnterableSystem")
            .GetType("Timberborn.EnterableSystem.Enterable", true)!)!;
        var method = native.LoadMod().GetType(typeof(TimberbornOwnedStructureRebuildApi).FullName!, true)!
            .GetMethod("WorkshopBlocker", BindingFlags.Static | BindingFlags.NonPublic)!;
        var stock = inventory.Bucket();
        object? Read() => method.Invoke(null, [stock, entrance]);
        Assert.Equal("Unsupported", method.Invoke(null, [stock, null]));
        Assert.Equal("Unsupported", method.Invoke(null, [null, entrance]));
        Assert.Null(Read());
        var good = Activator.CreateInstance(inventory.Type("Timberborn.Goods", "Timberborn.Goods.GoodAmount"), "Water", 1)!;
        Call(stock, "ReserveCapacity", good);
        Assert.Equal("Incoming", Read());
        Call(stock, "UnreserveCapacity", good);
        Call(stock, "GiveProduced", good);
        Assert.Null(Read());
        Call(stock, "ReserveStock", good);
        Assert.Equal("Outgoing", Read());
        Call(stock, "UnreserveStock", good);
        Assert.Null(Read());
        Call(stock, "TakeExisting", good);
        Assert.Null(Read());
    }
}
