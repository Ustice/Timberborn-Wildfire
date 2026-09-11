using System.Reflection;

namespace Wildfire.Timberborn.Tests;

public sealed class AshHarvestPlantProtectionTests
{
    [Theory]
    [InlineData(false, 1, true, true)]
    [InlineData(true, 1, true, false)]
    [InlineData(false, 2, true, false)]
    [InlineData(false, 1, false, false)]
    public void LivingPlantProtectsOnlyItsExactSoilBase(bool dead, int baseZ, bool present, bool expected)
    {
        var f = new NativeAshGrowthFixture();
        var plant = f.New("Timberborn.Planting", "Plantable");
        var body = f.New("Timberborn.BlockSystem", "BlockObject");
        var vector = f.Native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector3Int")!;
        object Position(int z) => Activator.CreateInstance(vector, 0, 0, z)!;
        NativeAshGrowthFixture.Set(body, "<CoordinatesAtBaseZ>k__BackingField", Position(baseZ));
        NativeAshGrowthFixture.Set(f.Living, "<IsDead>k__BackingField", dead);
        f.AttachCache(plant, body, f.Living);
        var blocks = NativePersistenceProxy.Create(f.T("Timberborn.BlockSystem", "IBlockService"), (method, args) =>
        {
            Assert.Equal("GetObjectsWithComponentAt", method.Name);
            Assert.Equal(Position(1), args[0]);
            Assert.Equal(plant.GetType(), method.GetGenericArguments().Single());
            var values = Array.CreateInstance(plant.GetType(), present ? 1 : 0);
            if (present) values.SetValue(plant, 0);
            return values;
        });
        var protection = f.Native.LoadMod().GetType("Wildfire.Timberborn.Ash.TimberbornAshHarvestPlantProtection")!;
        Assert.Equal(expected, protection.GetMethod("IsProtected", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [blocks, Position(1)]));
    }
}
