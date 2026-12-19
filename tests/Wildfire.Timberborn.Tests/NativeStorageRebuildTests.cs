using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using Wildfire.Timberborn.FireSafety;
using static Wildfire.Timberborn.Tests.NativeShorelineWaterFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeStorageRebuildTests
{
    [Fact]
    public void BothFactionsCoverPaidAboveGroundStorageAndExcludeTerrainCutouts()
    {
        using var native = new NativeManagedTestContext();
        using var archive = ZipFile.OpenRead(Path.Combine(native.ManagedPath, "../StreamingAssets/Modding/Blueprints.zip"));
        var supported = new List<string>();
        foreach (var entry in archive.Entries.Where(e => e.FullName.StartsWith("Buildings/Storage/", StringComparison.Ordinal)
            && e.Name.EndsWith(".blueprint.json", StringComparison.Ordinal)))
        {
            using var stream = entry.Open();
            using var json = JsonDocument.Parse(stream);
            var spec = json.RootElement;
            var name = spec.GetProperty("TemplateSpec").GetProperty("TemplateName").GetString()!;
            if (!name.EndsWith(".Folktails", StringComparison.Ordinal) && !name.EndsWith(".IronTeeth", StringComparison.Ordinal))
                continue;
            bool ordinary = spec.TryGetProperty("StockpileSpec", out var storage) &&
                !spec.TryGetProperty("BuildingTerrainCutoutSpec", out _) && !spec.TryGetProperty("FixedStockpileSpec", out _);
            Assert.Equal(ordinary, TimberbornOwnedStructureRebuildApi.IsStorage(name));
            Assert.Equal(ordinary, TimberbornOwnedStructureRebuildApi.Supports(name));
            if (!ordinary) continue;
            supported.Add(name);
            Assert.Contains(storage.GetProperty("WhitelistedGoodType").GetString(), new[] { "Pileable", "Liquid", "Box" });
            Assert.True(storage.GetProperty("MaxCapacity").GetInt32() > 0);
            Assert.NotEmpty(spec.GetProperty("BuildingSpec").GetProperty("BuildingCost").EnumerateArray());
        }
        Assert.Equal(8, supported.Count(s => s.EndsWith(".Folktails", StringComparison.Ordinal)));
        Assert.Equal(8, supported.Count(s => s.EndsWith(".IronTeeth", StringComparison.Ordinal)));
        Assert.False(TimberbornOwnedStructureRebuildApi.IsStorage("SmallTank.Custom"));
    }

    [Fact]
    public void EmptyReservedAndStockedAreDifferentNativeStates()
    {
        using var native = new NativeManagedTestContext();
        using var water = new NativeShorelineWaterFixture(native);
        var stock = water.Bucket();
        var amount = Activator.CreateInstance(water.Type("Timberborn.Goods", "Timberborn.Goods.GoodAmount"), "Water", 1)!;
        var method = native.LoadMod().GetType(typeof(TimberbornOwnedStructureRebuildApi).FullName!, true)!
            .GetMethod("StorageBlocker", BindingFlags.Static | BindingFlags.NonPublic)!;
        object? Read() => method.Invoke(null, [stock, null]);

        Assert.Equal("Unsupported", method.Invoke(null, [null, null]));
        Assert.Null(Read());
        Call(stock, "ReserveCapacity", amount);
        Assert.Equal("Incoming", Read());
        Assert.Equal(0, water.Stock(stock));
        Call(stock, "UnreserveCapacity", amount);
        Assert.Null(Read());
        Call(stock, "GiveProduced", amount);
        Assert.Null(Read());
        Call(stock, "ReserveStock", amount);
        Assert.Equal("Outgoing", Read());
        Call(stock, "UnreserveStock", amount);
        Assert.Null(Read());
        Assert.Equal(1, water.Stock(stock));
    }
}
