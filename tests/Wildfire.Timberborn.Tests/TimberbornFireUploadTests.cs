using Wildfire.Core;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Timberborn.Tests;

public sealed class TimberbornFireUploadTests
{
    [Fact]
    public void FreshFieldsPreserveUnownedMaterialAndOneBasedFootprintSlots()
    {
        var soil = WildfireMaterialFieldState.Empty with { MaterialClass = WildfireMaterialClass.Terrain };
        var grid = new FireGrid(3, 1, 1);
        var fresh = TimberbornFireUpload.Fresh(grid, [0, 1, ushort.MaxValue],
            [new(0, soil), new(3, WildfireMaterialFieldState.Unknown), new(3, WildfireMaterialFieldState.Empty)]);
        Assert.Equal(new uint[] { 0, 1, ushort.MaxValue }, fresh.Cells);
        Assert.Equal(new uint[] { soil.Pack(), WildfireMaterialFieldState.Unknown.Pack(), 0 }, fresh.Companions);
        Assert.Equal(new uint[] { 0, 3, 3 }, fresh.Targets);
        Assert.Equal(new uint[] { 0, 2, 3 }, fresh.Slots);
        Assert.True(fresh.Step.OwnsSettledCell(1, new(3, 2)));
        Assert.True(fresh.Step.OwnsSettledCell(2, new(3, 3)));
        Assert.False(fresh.Restored);
        var empty = TimberbornFireUpload.Fresh(grid, [1, 0, 0], []);
        Assert.All(empty.Companions, value => Assert.Equal(WildfireMaterialField.Empty.State.Pack(), value));
        Assert.All(empty.Slots, value => Assert.Equal(0u, value));
        Assert.Throws<ArgumentException>(() => TimberbornFireUpload.Fresh(grid, [0, 0, 0], [new(0, soil)]));
    }

    [Fact]
    public void RestoreUsesSavedSlotsAndPackedFieldsFromOneIndependentCopy()
    {
        var state = WildfireMaterialFieldState.Empty with { BurnHistory = 12, SoilContamination = 6 };
        var save = new FireSimSnapshot(FireSimSnapshot.CurrentVersion, new(2, 1, 1), 72,
            FireSimParameters.Default, uint.MaxValue, [0x8010, 3], [7, 0], [state.Pack(), 0], [19, 0], [77, 0],
            new(0, [new(19, 77)], []), [new(0, AddWater: 1)]);
        var upload = TimberbornFireUpload.Restore(save);
        save.Cells[0] = 0;
        save.TransportFields[0] = save.CompanionFields[0] = save.SlotIds[0] = 0;
        Assert.True(upload.Restored);
        Assert.Equal(uint.MaxValue, upload.Seed);
        Assert.Equal(72u, upload.Step.CurrentTick);
        Assert.Equal(1, upload.Step.PendingChangeCount);
        Assert.Equal(0x8010u, upload.Cells[0]);
        Assert.Equal(7u, upload.Transport[0]);
        Assert.Equal(state.Pack(), upload.Companions[0]);
        Assert.Equal(77u, upload.Slots[0]);
        Assert.True(upload.Step.OwnsSettledCell(0, new(19, 77)));
        Assert.Throws<ArgumentException>(() => TimberbornFireUpload.Restore(save));
    }
}
