using static Wildfire.Timberborn.Tests.NativeSoilFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class FanRangeTests
{
    [Theory]
    [InlineData(1, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, 1)]
    [InlineData(0, -1)]
    public void RangeNeedsTwoConsecutiveOpenCellsAtHeadHeight(int dx, int dy)
    {
        var point = Native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector3Int")!;
        object Vector(int x, int y, int z) => Activator.CreateInstance(point, x, y, z)!;
        object At(int step) => Vector(10 + step * dx, 10 + step * dy, 8);
        int border = 7, cliff = 8, building = 8, flood = 8;
        var terrain = NativePersistenceProxy.Create(T("TerrainSystem.ITerrainService"), (m, args) => m.Name switch
        {
            "Contains" => !At(border).Equals(args[0]),
            "Underground" => At(cliff).Equals(args[0]),
            _ => throw new InvalidOperationException(m.Name)
        });
        var blocks = NativePersistenceProxy.Create(T("BlockSystem.IBlockService"), (m, args) =>
            m.Name == "AnyObjectAt" ? At(building).Equals(args[0]) : throw new InvalidOperationException(m.Name));
        var water = NativePersistenceProxy.Create(T("WaterSystem.IThreadSafeWaterMap"), (m, args) =>
            m.Name == "CellIsUnderwater" ? At(flood).Equals(args[0]) : throw new InvalidOperationException(m.Name));
        var range = Activator.CreateInstance(Mod("Fan.FanRange"), terrain, blocks, water, null, null, null, null)!;
        void Check(int length)
        {
            var line = Call(range, "OpenLine", At(0), Vector(dx, dy, 0));
            Assert.Equal(length, Get(line, "Count"));
            Assert.Equal(length == 0 ? null : At(length - 1), Get(line, "Outlet"));
        }

        Check(7);
        border = 6;
        Check(6);
        cliff = 4;
        Check(4);
        flood = 2;
        Check(2);
        building = 1;
        Check(0);
        building = 0;
        Check(0);
        building = flood = cliff = border = 8;
        Check(7);
    }
}
