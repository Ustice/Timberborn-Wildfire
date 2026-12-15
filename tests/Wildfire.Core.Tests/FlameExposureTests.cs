namespace Wildfire.Core.Tests;

public sealed class FlameExposureTests
{
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-000000000002");

    [Fact]
    public void OnlyAnOccupiedFlameCountsEvenAtTheTopOfTheMap()
    {
        var grid = new FireGrid(2, 2, 3);
        var cells = new ushort[grid.CellCount];
        cells[grid.ToIndex(0, 0, 2)] = 0x71f1;
        cells[grid.ToIndex(0, 0, 0)] = 0x11ff; // Hot, without flame.
        cells[grid.ToIndex(1, 0, 0)] = 0x71f0; // Exhausted.
        Assert.False(FlameExposure.Touching(grid, cells, 0, 0, 0));
        Assert.False(FlameExposure.Touching(grid, cells, 1, 0, 0));
        Assert.True(FlameExposure.Touching(grid, cells, 0, 0, 1));
        Assert.True(FlameExposure.Touching(grid, cells, 0, 0, 2));
        Assert.False(FlameExposure.Touching(grid, cells, 1, 0, 2));
    }

    [Fact]
    public void WetFurBuysOneMoreStepAndReloadDoesNotRepeatAnInjury()
    {
        var exposure = new FlameExposure();
        Assert.Empty(exposure.Advance(17, [new(A, false), new(B, true)]));
        var resumed = new FlameExposure();
        resumed.Restore(exposure.Encode()!);
        Assert.Empty(resumed.Advance(17, [new(A, false), new(B, true)]));
        Assert.Equal([A], resumed.Advance(18, [new(A, false), new(B, true)]));
        exposure.Restore(resumed.Encode()!);
        Assert.Equal([B], exposure.Advance(19, [new(B, true)]));
        Assert.Null(exposure.Encode());
    }

    [Fact]
    public void InsulationGivesDryResidentsTheWetFurWindowWithoutStackingOrResettingOnReload()
    {
        var exposure = new FlameExposure();
        FlameContact[] contacts = [new(A, false) { Insulated = true }, new(B, true) { Insulated = true }];
        Assert.Empty(exposure.Advance(1, contacts));
        Assert.Empty(exposure.Advance(2, contacts));
        var resumed = new FlameExposure();
        resumed.Restore(exposure.Encode()!);
        Assert.Empty(resumed.Advance(2, contacts));
        Assert.Equal([A, B], resumed.Advance(3, contacts));
        Assert.Null(resumed.Encode());
    }

    [Fact]
    public void ChangingGearDuringContactPreservesAccumulatedHeat()
    {
        var exposure = new FlameExposure();
        FlameContact dry = new(A, false);
        var suited = dry with { Insulated = true };
        Assert.Empty(exposure.Advance(5, [dry]));
        Assert.Empty(exposure.Advance(6, [suited]));
        Assert.Equal($"6/{A:N}/5", exposure.Encode());
        Assert.Equal([A], exposure.Advance(7, [dry]));
        Assert.Empty(exposure.Advance(8, [suited]));
        Assert.Empty(exposure.Advance(9, []));
        Assert.Empty(exposure.Advance(10, [dry]));
        Assert.Equal([A], exposure.Advance(11, [dry]));
    }

    [Fact]
    public void LeavingTheFlameOrMissingASampleBreaksContact()
    {
        var exposure = new FlameExposure();
        Assert.Empty(exposure.Advance(1, [new(A, false)]));
        Assert.Empty(exposure.Advance(2, [new(B, false)]));
        Assert.Empty(exposure.Advance(3, [new(A, false)]));
        Assert.Empty(exposure.Advance(5, [new(A, false)]));
        Assert.Empty(exposure.Advance(6, [new(A, true)]));
        Assert.Empty(exposure.Advance(7, []));
        Assert.Null(exposure.Encode());
    }

    [Fact]
    public void RejectedInputsCannotEraseOrDuplicateAValidContact()
    {
        var exposure = new FlameExposure();
        Assert.Empty(exposure.Advance(9, [new(A, false)]));
        Assert.Throws<ArgumentException>(() => exposure.Advance(10, [new(A, false), new(A, false)]));
        Assert.Throws<FormatException>(() => exposure.Restore("bad"));
        Assert.Equal([A], exposure.Advance(10, [new(A, false)]));
        Assert.Empty(exposure.Advance(10, [new(A, false)]));
        exposure.Clear();
        Assert.Empty(exposure.Advance(11, [new(A, false)]));
    }

    [Theory]
    [InlineData("1/00000000000000000000000000000001/6")]
    [InlineData("1/00000000000000000000000000000001/3/00000000000000000000000000000001/3")]
    [InlineData("1/00000000000000000000000000000000/2")]
    [InlineData("1/invalid")]
    public void RejectInvalidExposure(string encoded)
    {
        var exposure = new FlameExposure();
        Assert.Throws<FormatException>(() => exposure.Restore(encoded));
        Assert.Null(exposure.Encode());
    }
}
