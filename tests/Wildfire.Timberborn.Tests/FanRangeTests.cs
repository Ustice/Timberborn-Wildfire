using Wildfire.Core;
using Wildfire.Timberborn.Fan;
using Wildfire.Timberborn.FireSafety;
using static Wildfire.Timberborn.Tests.NativeSoilFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class FanRangeTests
{
    [Fact]
    public void FanSamplesOnlyTheOpenPrefixAndKeepsTheGradeOfEachParcel()
    {
        using var native = new NativeRuntimeContracts<FanRangeTests>();
        native.Run(nameof(SampleFan));
    }

    private static void SampleFan()
    {
        var grid = new FireGrid(5, 2, 2);
        var cells = new ushort[grid.CellCount];
        var transport = new uint[grid.CellCount];
        var field = new FireFieldObservation(grid.Width, grid.Height, grid.Depth, cells, transport);
        var line = new FanLine(new(3, 1, 1), new(-1, 0, 0), FanDraft.Reach);
        Span<FanCell> air = stackalloc FanCell[FanDraft.Reach];
        var smoke = WildfireTransportFieldState.Empty with { Smoke = 4, SmokeContamination = 5 };
        int inlet = grid.ToIndex(3, 1, 1);
        transport[inlet] = smoke.Pack();

        Assert.Equal(4, line.Sample(grid, field, air));
        Assert.Equal(new FanCell(inlet, smoke), air[0]);
        Assert.Equal(grid.ToIndex(0, 1, 1), air[3].Index);
        cells[grid.ToIndex(1, 1, 1)] = PackedCell.Pack(0, 0, 0, 0, 1, 0);
        Assert.Equal(2, line.Sample(grid, field, air));
        Assert.Equal(new FanCell(grid.ToIndex(2, 1, 1), WildfireTransportFieldState.Empty), air[1]);
        cells[inlet] = cells[grid.ToIndex(1, 1, 1)];
        Assert.Equal(0, line.Sample(grid, field, air));
    }

    [Fact]
    public void UpdraftUsesTheFirstTileInFrontAndStopsAtTheCeiling()
    {
        using var native = new NativeRuntimeContracts<FanRangeTests>();
        native.Run(nameof(SampleUpdraft));
    }

    private static void SampleUpdraft()
    {
        var grid = new FireGrid(2, 3, 8);
        var cells = new ushort[grid.CellCount];
        var transport = new uint[grid.CellCount];
        var field = new FireFieldObservation(2, 3, 8, cells, transport);
        var line = new FanLine(new(1, 2, 1), new(0, 0, 1), FanDraft.Reach);
        var smoke = WildfireTransportFieldState.Empty with { Smoke = 5, SmokeContamination = 3 };
        int inlet = grid.ToIndex(1, 2, 1);
        transport[inlet] = smoke.Pack();
        Span<FanCell> air = stackalloc FanCell[FanDraft.Reach];
        Assert.Equal(7, line.Sample(grid, field, air));
        Assert.Equal(new FanCell(inlet, smoke), air[0]);
        Assert.Equal(grid.ToIndex(1, 2, 7), air[6].Index);
        cells[grid.ToIndex(1, 2, 3)] = PackedCell.SetTerrain(0, 1);
        Assert.Equal(2, line.Sample(grid, field, air));
        Assert.Equal(grid.ToIndex(1, 2, 2), air[1].Index);
    }

    [Fact]
    public void CopyingAnUpdraftDoesNotTransferMotorCredit()
    {
        var type = Mod("Fan.SmokeFan");
        object Fan() => Activator.CreateInstance(type, new object?[] { null })!;
        var source = Fan();
        var other = Fan();
        Assert.Equal(false, Get(other, "Updraft"));
        Call(source, "set_Updraft", true);
        Call(source, "Commit", new FanDraft(725));
        Call(other, "Commit", new FanDraft(180));
        Call(other, "DuplicateFrom", source);
        Assert.Equal(true, Get(other, "Updraft"));
        Assert.Equal(new FanDraft(180), Get(other, "Draft"));
        Assert.Equal(new FanDraft(725), Get(source, "Draft"));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, 1)]
    [InlineData(0, -1)]
    [InlineData(0, 0)]
    public void RangeNeedsTwoConsecutiveOpenCells(int dx, int dy)
    {
        var point = Native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector3Int")!;
        object Vector(int x, int y, int z) => Activator.CreateInstance(point, x, y, z)!;
        int dz = dx == 0 && dy == 0 ? 1 : 0;
        object At(int step) => Vector(10 + step * dx, 10 + step * dy, 8 + step * dz);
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
            var line = Call(range, "OpenLine", At(0), Vector(dx, dy, dz));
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
